"""A bare Chrome DevTools Protocol client for the build's tab on a phone or tablet (backlog task 58).

Playwright's connect_over_cdp attaches to every tab and turns on several domains in each; on the tablet the open
session alone took the game from 46-48 to 33-35 fps. This client opens one websocket to the build's tab and enables
nothing it does not need: Runtime.evaluate, Page.captureScreenshot and Input.dispatchTouchEvent work without an
*.enable call. Never send Debugger.enable: with the debugger on, Chrome recompiles the wasm for debugging (22-28 fps).

    async with BuildTab.open() as tab:              # the build's tab (localhost / 127.0.0.1)
        fps = await tab.evaluate(FRAMES_JS, 5)      # a function source and its arguments
Only the build's tab is opened; the other tabs are listed by Chrome but never read or touched.
"""
import asyncio
import json
import os
import sys
import urllib.parse
import urllib.request

import websockets

CDP_PORT = os.environ.get('PHONE_CDP_PORT', '9333')
CDP_HTTP = 'http://127.0.0.1:' + CDP_PORT
LOCAL_ORIGINS = ('http://localhost:', 'http://127.0.0.1:')
# Where the 'blank' command parks the build's tab; 'load' takes that tab again (Chrome on Android refuses new tabs
# over CDP).
BLANK_URL = 'about:blank#projectb-build'


class CdpError(Exception):
    pass


def origin(url):
    parts = url.split('/')
    return '/'.join(parts[:3]) if len(parts) >= 3 else url


def _http(path, method='GET'):
    request = urllib.request.Request(CDP_HTTP + path, method=method)
    with urllib.request.urlopen(request, timeout=10) as reply:
        return json.loads(reply.read().decode('utf-8'))


def find_build_target(load_url=None):
    """The build's tab: served from this PC (any local port), or parked on BLANK_URL. None if there is none."""
    pages = [t for t in _http('/json/list') if t.get('type') == 'page']
    for t in pages:
        url = t.get('url', '')
        if (load_url and url.startswith(origin(load_url))) or url.startswith(LOCAL_ORIGINS) or \
                (load_url and url == BLANK_URL):
            return t
    return None


def new_target(url):
    try:
        return _http('/json/new?' + urllib.parse.quote(url, safe=':/?#=&'), method='PUT')
    except Exception as error:
        sys.exit(f'Chrome did not open a tab ({error}). Open the address with an intent, then run load again:\n'
                 f'  adb shell am start -a android.intent.action.VIEW -d {url} '
                 f'-n com.android.chrome/com.google.android.apps.chrome.Main')


class BuildTab:
    """One websocket to one tab: send() waits for the reply, on() subscribes to an event."""

    def __init__(self, target):
        self.target = target
        self._ws = None
        self._next = 0
        self._pending = {}
        self._handlers = {}
        self._reader = None

    @classmethod
    def open(cls, load_url=None):
        target = find_build_target(load_url)
        if target is None:
            if load_url is None:
                sys.exit('no tab with the build (localhost / 127.0.0.1): open it with the load command first')
            target = new_target(BLANK_URL)
        return cls(target)

    async def __aenter__(self):
        # No size limit: screenshots and traces come back in one message.
        self._ws = await websockets.connect(self.target['webSocketDebuggerUrl'], max_size=None, ping_interval=None)
        self._reader = asyncio.ensure_future(self._read())
        return self

    async def __aexit__(self, *exc):
        self._reader.cancel()
        await self._ws.close()

    async def _read(self):
        try:
            async for text in self._ws:
                message = json.loads(text)
                if 'id' in message:
                    future = self._pending.pop(message['id'], None)
                    if future and not future.done():
                        future.set_result(message)
                else:
                    for handler in self._handlers.get(message.get('method'), ()):
                        handler(message.get('params', {}))
        except websockets.ConnectionClosed:
            pass
        for future in self._pending.values():
            if not future.done():
                future.set_exception(CdpError('the tab closed the connection'))

    def on(self, method, handler):
        self._handlers.setdefault(method, []).append(handler)

    async def send(self, method, params=None, timeout=120):
        self._next += 1
        future = asyncio.get_running_loop().create_future()
        self._pending[self._next] = future
        await self._ws.send(json.dumps({'id': self._next, 'method': method, 'params': params or {}}))
        reply = await asyncio.wait_for(future, timeout)
        if 'error' in reply:
            raise CdpError(f'{method}: {reply["error"].get("message")}')
        return reply.get('result', {})

    async def evaluate(self, function, *args, timeout=120):
        """Calls a JavaScript function source ("(a) => ...") with JSON arguments and returns its value (a promise is
        awaited)."""
        source = f'({function.strip()})({", ".join(json.dumps(a) for a in args)})'
        result = await self.send('Runtime.evaluate', {'expression': source, 'awaitPromise': True,
                                                      'returnByValue': True}, timeout=timeout)
        if 'exceptionDetails' in result:
            details = result['exceptionDetails']
            raise CdpError((details.get('exception') or {}).get('description') or details.get('text'))
        return result.get('result', {}).get('value')

    async def bring_to_front(self):
        await self.send('Page.bringToFront')
