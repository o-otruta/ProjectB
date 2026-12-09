mergeInto(LibraryManager.library, {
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

        document.addEventListener("visibilitychange", function() {
            notifyHidden(document.hidden);
        });

        window.addEventListener("blur", function() {
            notifyHidden(true);
        });

        window.addEventListener("pagehide", function() {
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

    // 1 when the primary pointer is a finger and there is no fine pointer (mouse, touchpad) at all: a phone, or a
    // tablet without a mouse. Touchscreen laptops have a fine pointer, so they stay on keyboard and mouse.
    ProjectB_IsTouchPrimary: function() {
        try {
            return window.matchMedia("(pointer: coarse)").matches && !window.matchMedia("(any-pointer: fine)").matches ? 1 : 0;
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
