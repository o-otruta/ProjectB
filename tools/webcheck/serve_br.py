"""Local HTTP server for a Unity WebGL build compressed with Brotli (no decompression fallback).

Usage: python tools/webcheck/serve_br.py <build output dir with index.html> <port>
Serves *.br with Content-Encoding: br (as CrazyGames does), no caching, on 127.0.0.1 only.
"""
import functools
import http.server
import sys

TYPES = {
    '.wasm.br': 'application/wasm',
    '.js.br': 'application/javascript',
    '.data.br': 'application/octet-stream',
    '.symbols.json.br': 'application/octet-stream',
}


class Handler(http.server.SimpleHTTPRequestHandler):
    def end_headers(self):
        path = self.path.split('?', 1)[0]
        for suffix, ctype in TYPES.items():
            if path.endswith(suffix):
                self.send_header('Content-Encoding', 'br')
                break
        self.send_header('Cache-Control', 'no-store')
        super().end_headers()

    def guess_type(self, path):
        for suffix, ctype in TYPES.items():
            if str(path).endswith(suffix):
                return ctype
        return super().guess_type(path)

    def log_message(self, fmt, *args):
        pass


if __name__ == '__main__':
    root, port = sys.argv[1], int(sys.argv[2])
    handler = functools.partial(Handler, directory=root)
    with http.server.ThreadingHTTPServer(('127.0.0.1', port), handler) as httpd:
        httpd.serve_forever()
