// Desktop first visit (21.17): while the wasm and data still download, compile and link the GPU programs Unity will
// link later, in a hidden WebGL2 context with Unity's context attributes and extensions. The browser keeps each linked
// program in its program cache (keyed by the sources, the pre-link state and the context's extensions), so Unity's own
// links hit it instead of compiling HLSL on the main thread (ANGLE on D3D11: ~60 ms a program, 87 programs).
//
// Only with KHR_parallel_shader_compile (desktop Chrome / Edge): the driver compiles on its own threads and the page
// polls COMPLETION_STATUS_KHR, never waiting. Android Chrome has no such extension; there a hidden compile would block
// the main thread (measured on a Galaxy S10: +1 s). Phones and tablets are skipped before any context exists; on a
// desktop browser without the extension the one context is dropped right away.
//
// The program list is StreamingAssets/ShaderPrecompile/programs.json.gz (CrazyGames ignores index.html and extra JS
// files of Unity games, but serves StreamingAssets), recorded by tools/webcheck/capture_shader_programs.py on a
// desktop Chrome. Starts from the framework's top level (__postset) with a fetch only. The page's first WebGL context
// blocks the main thread for ~0.3 s (the GPU process starts), and the postset runs before the framework starts the
// wasm download and while the loader still looks the data file up in IndexedDB, so the context is created once the
// list is here and the data download runs. Nothing stays alive: each program and its shaders are deleted once linked,
// the context is dropped at the end (see drop). window.__pbPrecompile shows the state; window.__pbPrecompileDisabled =
// true before load turns it off.
var ProjectBShaderPrecompileLibrary = {
    $ProjectBShaderPrecompile__deps: ['$GL'],
    $ProjectBShaderPrecompile__postset: 'ProjectBShaderPrecompile.start();',
    $ProjectBShaderPrecompile: {
        FILE: 'ShaderPrecompile/programs.json.gz',
        PROGRAMS_PER_TASK: 6,
        POLL_MS: 25,
        DOWNLOAD_WAIT_MS: 1000,
        TIMEOUT_MS: 30000,
        status: { state: 'not started' },

        start: function () {
            var self = ProjectBShaderPrecompile;
            var status = { state: 'starting', programs: 0, linked: 0, failed: 0, startMs: Math.round(performance.now()) };
            self.status = status;
            try { window.__pbPrecompile = status; } catch (e) {}
            var fail = function (error) {
                status.state = 'error';
                status.error = String((error && error.message) || error);
            };
            try {
                if (window.__pbPrecompileDisabled) { status.state = 'disabled'; return; }
                if (self.isPhoneOrTablet()) { status.state = 'mobile'; return; }
                if (typeof WebGL2RenderingContext === 'undefined') { status.state = 'no webgl2'; return; }
                status.state = 'fetching';
                var base = (typeof Module !== 'undefined' && Module.streamingAssetsUrl) || 'StreamingAssets';
                fetch(base + '/' + self.FILE).then(function (response) {
                    if (!response.ok) throw new Error('HTTP ' + response.status);
                    return response.arrayBuffer();
                }).then(self.decode).then(function (list) {
                    status.fetchedMs = Math.round(performance.now());
                    self.afterDataDownloadStarts(function () {
                        try { self.compile(list); } catch (error) { fail(error); }
                    });
                }).catch(fail);
            } catch (error) {
                fail(error);
            }
        },

        // Android has no KHR_parallel_shader_compile. Tablets ask for the desktop site (Chrome on Android tablets by
        // default, iPadOS always), so their UA reads as Linux or a Mac: a device whose only pointer is touch, without a
        // hovering fine pointer (mouse, touchpad), counts as a tablet too. window.__pbPrecompileForce skips this check.
        isPhoneOrTablet: function () {
            if (window.__pbPrecompileForce) return false;
            var ua = navigator.userAgent || '';
            if (/Android|iPhone|iPad|iPod/i.test(ua)) return true;
            if (navigator.userAgentData && navigator.userAgentData.mobile) return true;
            if (!(navigator.maxTouchPoints > 0)) return false;
            var desktopPointer = window.matchMedia && matchMedia('(any-hover: hover)').matches && matchMedia('(any-pointer: fine)').matches;
            return !desktopPointer;
        },

        // The loader marks a download started on its first progress (or load) event: Module.downloadProgress.dataUrl.
        afterDataDownloadStarts: function (then) {
            var self = ProjectBShaderPrecompile;
            var since = performance.now();
            var check = function () {
                var progress = typeof Module !== 'undefined' ? Module.downloadProgress : null;
                var data = progress && progress.dataUrl;
                if ((data && data.started) || performance.now() - since > self.DOWNLOAD_WAIT_MS) then();
                else setTimeout(check, 16);
            };
            check();
        },

        newContext: function (attributes) {
            var canvas = document.createElement('canvas');
            canvas.width = 1;
            canvas.height = 1;
            canvas.__pbPrecompile = true; // tools/webcheck hooks skip this context
            return canvas.getContext('webgl2', attributes || {});
        },

        // The context is never lost on purpose (WEBGL_lose_context), as a precaution: where the browser virtualizes GL
        // contexts (Chrome on Android, which the gate already skips) a simulated loss might reach Unity's context. Its
        // programs are deleted; the empty context goes with the garbage collector once nothing refers to it.
        drop: function (gl) {
            try { gl.canvas.width = gl.canvas.height = 0; } catch (e) {}
        },

        // A host may already serve the file decoded (Content-Encoding: gzip): look at the gzip magic, not the name.
        decode: function (buffer) {
            var bytes = new Uint8Array(buffer);
            if (bytes.length < 2 || bytes[0] !== 0x1f || bytes[1] !== 0x8b) return JSON.parse(new TextDecoder().decode(bytes));
            if (typeof DecompressionStream === 'undefined') throw new Error('no DecompressionStream');
            var stream = new Blob([bytes]).stream().pipeThrough(new DecompressionStream('gzip'));
            return new Response(stream).text().then(JSON.parse);
        },

        compile: function (list) {
            var self = ProjectBShaderPrecompile;
            var status = self.status;
            status.contextMs = Math.round(performance.now());
            var gl = self.newContext(list.attributes);
            if (!gl) { status.state = 'no webgl2'; return; }
            var parallel = gl.getExtension('KHR_parallel_shader_compile');
            if (!parallel) { self.drop(gl); status.state = 'no parallel compile'; return; }
            // Unity's context: Emscripten's extension set (GL.initExtensions), then the ones Unity asks for itself.
            GL.initExtensions({ GLctx: gl, version: 2 });
            var extensions = list.extensions || [];
            for (var e = 0; e < extensions.length; e++) gl.getExtension(extensions[e]);

            var sources = list.sources || [];
            var programs = list.programs || [];
            var pending = [];
            var issued = 0;
            var finished = false;
            status.programs = programs.length;
            status.state = 'compiling';

            var finish = function (state) {
                if (finished) return;
                finished = true;
                for (var i = 0; i < pending.length; i++) self.release(gl, pending[i]);
                pending.length = 0;
                self.drop(gl);
                status.state = state;
                status.doneMs = Math.round(performance.now());
            };

            // A few programs per task: the loader and Unity's own start keep running between batches.
            var issue = function () {
                if (finished) return;
                var end = Math.min(issued + self.PROGRAMS_PER_TASK, programs.length);
                for (; issued < end; issued++) {
                    var entry = programs[issued];
                    var program = gl.createProgram();
                    var shaders = [];
                    for (var s = 0; s < entry.s.length; s++) {
                        var shader = gl.createShader(entry.s[s][0]);
                        gl.shaderSource(shader, sources[entry.s[s][1]]);
                        gl.compileShader(shader);
                        gl.attachShader(program, shader);
                        shaders.push(shader);
                    }
                    var binds = entry.b || [];
                    for (var b = 0; b < binds.length; b++) gl.bindAttribLocation(program, binds[b][0], binds[b][1]);
                    gl.linkProgram(program);
                    pending.push({ program: program, shaders: shaders });
                }
                if (issued < programs.length) setTimeout(issue, 0);
                else status.issuedMs = Math.round(performance.now());
            };

            // A link is stored in the cache once its result is read: read LINK_STATUS only after COMPLETION_STATUS_KHR
            // says it is ready, so the read never waits.
            var poll = function () {
                if (finished) return;
                for (var i = pending.length - 1; i >= 0; i--) {
                    var item = pending[i];
                    if (!gl.getProgramParameter(item.program, parallel.COMPLETION_STATUS_KHR)) continue;
                    if (gl.getProgramParameter(item.program, gl.LINK_STATUS)) status.linked++;
                    else status.failed++;
                    self.release(gl, item);
                    pending.splice(i, 1);
                }
                if (issued >= programs.length && pending.length === 0) finish('done');
                else if (performance.now() - status.contextMs > self.TIMEOUT_MS) finish('timeout');
                else setTimeout(poll, self.POLL_MS);
            };

            issue();
            setTimeout(poll, self.POLL_MS);
        },

        release: function (gl, item) {
            for (var i = 0; i < item.shaders.length; i++) gl.deleteShader(item.shaders[i]);
            gl.deleteProgram(item.program);
        }
    },

    // The state as JSON, for the DEV log. Its C# caller also keeps this library (and the start above) in the build.
    ProjectB_ShaderPrecompileStatus__deps: ['$ProjectBShaderPrecompile'],
    ProjectB_ShaderPrecompileStatus: function () {
        var text = '{}';
        try { text = JSON.stringify(ProjectBShaderPrecompile.status); } catch (e) {}
        var size = lengthBytesUTF8(text) + 1;
        var buffer = _malloc(size);
        stringToUTF8(text, buffer, size);
        return buffer;
    }
};

mergeInto(LibraryManager.library, ProjectBShaderPrecompileLibrary);
