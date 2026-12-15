mergeInto(LibraryManager.library, {
    ProjectB_RegisterBrowserHooks__deps: ['$WEBAudio'],
    ProjectB_RegisterBrowserHooks: function(gameObjectNamePtr) {
        if (window.__projectbHooksInstalled) return;
        window.__projectbHooksInstalled = true;

        var goName = UTF8ToString(gameObjectNamePtr);

        window.addEventListener("keydown", function(e) {
            var active = document.activeElement;
            if (active && (active.tagName === "INPUT" || active.tagName === "TEXTAREA")) return;
            if (e.code === "Space" || e.code === "ArrowUp" || e.code === "ArrowDown" || e.code === "ArrowLeft" || e.code === "ArrowRight") {
                e.preventDefault();
            }
        }, { passive: false });

        function notifyHidden(isHidden) {
            try {
                if (typeof SendMessage === "function") {
                    SendMessage(goName, "OnBrowserVisibilityChanged", isHidden ? "1" : "0");
                }
            } catch (err) {}
        }

        // Run In Background is on, so Unity no longer pauses its audio when the page loses focus; a hidden tab stops
        // the frames but not the WebAudio sources already playing. Suspend the context while the page is hidden and
        // resume only a context we suspended: Unity's own statechange handler pauses and resumes its channels.
        var audioSuspendedByHidden = false;
        function setAudioHidden(isHidden) {
            try {
                var ctx = WEBAudio && WEBAudio.audioContext;
                if (!ctx) return;
                if (isHidden && ctx.state === "running") {
                    audioSuspendedByHidden = true;
                    ctx.suspend().catch(function() {});
                } else if (!isHidden && audioSuspendedByHidden) {
                    audioSuspendedByHidden = false;
                    ctx.resume().catch(function() {});
                }
            } catch (err) {}
        }

        document.addEventListener("visibilitychange", function() {
            setAudioHidden(document.hidden);
            notifyHidden(document.hidden);
        });

        window.addEventListener("blur", function() {
            notifyHidden(true);
        });

        // Back in the iframe without a visibility change (a click on the portal page and back): the player is here again.
        window.addEventListener("focus", function() {
            if (!document.hidden) notifyHidden(false);
        });

        window.addEventListener("pagehide", function() {
            setAudioHidden(true);
            notifyHidden(true);
        });

        function onFirstGesture() {
            window.removeEventListener("pointerdown", onFirstGesture, true);
            window.removeEventListener("keydown", onFirstGesture, true);
            window.removeEventListener("touchstart", onFirstGesture, true);
            try {
                if (typeof SendMessage === "function") {
                    SendMessage(goName, "OnBrowserUserGesture", "");
                }
            } catch (err) {}
        }

        window.addEventListener("pointerdown", onFirstGesture, { passive: true, capture: true });
        window.addEventListener("keydown", onFirstGesture, { passive: true, capture: true });
        window.addEventListener("touchstart", onFirstGesture, { passive: true, capture: true });
    },

    ProjectB_HideLoader: function() {
        try {
            if (window.projectBLoader && window.projectBLoader.hide) {
                window.projectBLoader.hide();
            }
        } catch (err) {}
    },

    // The game's own loading screen is drawn: the HTML overlay steps aside, hide() still marks "game ready" (21.17).
    ProjectB_HandOffLoader: function() {
        try {
            if (window.projectBLoader && window.projectBLoader.handOff) {
                window.projectBLoader.handOff();
            }
        } catch (err) {}
    },

    // Canvas backbuffer = CSS size x Module.devicePixelRatio (read by the player every frame). The loader's own value
    // (our template, or the CrazyGames loader: 1 on iOS and low-memory Android, else the native ratio) is kept on the
    // first call, and ratio <= 0 restores it.
    ProjectB_SetDevicePixelRatio: function(ratio) {
        try {
            if (Module.__projectbLoaderDpr === undefined) Module.__projectbLoaderDpr = Module.devicePixelRatio || window.devicePixelRatio || 1;
            Module.devicePixelRatio = ratio > 0 ? ratio : Module.__projectbLoaderDpr;
        } catch (err) {}
    },

    ProjectB_GetDevicePixelRatio: function() {
        try {
            return Module.devicePixelRatio || window.devicePixelRatio || 1;
        } catch (err) {
            return 1;
        }
    },

    // The pixel ratio the loader set, before any change from the game.
    ProjectB_GetLoaderDevicePixelRatio: function() {
        try {
            if (Module.__projectbLoaderDpr === undefined) Module.__projectbLoaderDpr = Module.devicePixelRatio || window.devicePixelRatio || 1;
            return Module.__projectbLoaderDpr;
        } catch (err) {
            return 1;
        }
    },

    ProjectB_GetWindowDevicePixelRatio: function() {
        return window.devicePixelRatio || 1;
    },

    // 1 while the page is not visible. A tab opened in the background never gets the focus, so it never fires blur or
    // visibilitychange either; the browser still runs it at about one frame a second.
    ProjectB_IsPageHidden: function() {
        try {
            return document.hidden || document.visibilityState === "hidden" ? 1 : 0;
        } catch (err) {
            return 0;
        }
    },

    // Display refresh clock: a requestAnimationFrame loop keeps the intervals between frame timestamps. Every callback
    // of a frame gets the same timestamp, the start of the vsync the frame began on, so the intervals are whole
    // multiples of the refresh even while the main thread is busy; the wall clock inside the frame is not (a game
    // whose frames take 18-25 ms on a 90 Hz screen sees anything from 16 to 31 ms there). A hidden tab runs no
    // callbacks, so it adds nothing. Returns 1 once the loop runs.
    ProjectB_StartVsyncClock: function() {
        try {
            if (window.__projectbVsyncClock) return 1;
            var clock = { last: 0, ring: new Float32Array(64), write: 0, read: 0 };
            window.__projectbVsyncClock = clock;
            var tick = function(stamp) {
                if (clock.last > 0) {
                    clock.ring[clock.write & 63] = stamp - clock.last;
                    clock.write++;
                }
                clock.last = stamp;
                window.requestAnimationFrame(tick);
            };
            window.requestAnimationFrame(tick);
            return 1;
        } catch (err) {
            return 0;
        }
    },

    // Copies the intervals since the last call (up to max, oldest first; older ones past the ring's 64 are dropped)
    // into the float buffer and returns how many.
    ProjectB_ReadVsyncIntervals: function(bufferPtr, max) {
        var clock = window.__projectbVsyncClock;
        if (!clock) return 0;
        if (clock.write - clock.read > 64) clock.read = clock.write - 64;
        var n = 0;
        var base = bufferPtr >> 2;
        while (clock.read < clock.write && n < max) {
            HEAPF32[base + n] = clock.ring[clock.read & 63];
            clock.read++;
            n++;
        }
        return n;
    },

    // 1 when the primary pointer is a finger and nothing can hover (no mouse, touchpad or trackball): a phone, or a
    // tablet without a mouse. A stylus digitizer counts as a fine pointer that cannot hover, so tablets with pen
    // support (Lenovo Xiaoxin Pad: any-pointer fine, any-hover none) are touch too; asking for "no fine pointer"
    // put them on keyboard hints. Touchscreen laptops have a touchpad that hovers, so they stay on keyboard and mouse.
    ProjectB_IsTouchPrimary: function() {
        try {
            return window.matchMedia("(pointer: coarse)").matches && !window.matchMedia("(any-hover: hover)").matches ? 1 : 0;
        } catch (err) {
            return 0;
        }
    },

    // Writes /idbfs (PlayerPrefs) to IndexedDB. Unity 6 queues these writes itself (IDBFS.queuePersist: one at a time,
    // one more if the data changed meanwhile). A direct FS.syncfs would run next to the previous one and log
    // "2 FS.syncfs operations in flight at once" as a console error.
    ProjectB_FlushStorage: function() {
        try {
            if (typeof IDBFS !== "undefined" && IDBFS.queuePersist && Module.__unityIdbfsMount) {
                IDBFS.queuePersist(Module.__unityIdbfsMount.mount);
            } else if (typeof FS !== "undefined" && FS.syncfs && !FS.syncFSRequests) {
                FS.syncfs(false, function(err) {});
            }
        } catch (err) {}
    },

    // DEV device probe: window.projectBProbe("command args") runs DebugCheatMenu.ProbeCommand and returns its reply
    // (SendMessage is synchronous). Used over CDP by tools/webcheck/phone_probe.py.
    ProjectB_RegisterProbe: function(gameObjectNamePtr) {
        var goName = UTF8ToString(gameObjectNamePtr);
        window.projectBProbe = function(command) {
            window.__projectbProbeReply = null;
            SendMessage(goName, "ProbeCommand", String(command));
            return window.__projectbProbeReply;
        };
    },

    ProjectB_ProbeReply: function(replyPtr) {
        window.__projectbProbeReply = UTF8ToString(replyPtr);
    }
});
