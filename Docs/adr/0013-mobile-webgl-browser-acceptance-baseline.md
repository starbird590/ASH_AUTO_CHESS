# Mobile WebGL browser acceptance baseline

The first acceptance baseline for the mobile WebGL build is Android Chrome and iPhone Safari. In both browsers, the game must load in the intended landscape fullscreen form wherever the browser permits fullscreen and orientation lock, and it must support reliable unit drag interactions during deployment. Browser zoom, page scroll, and pull-to-refresh must not interfere with game touch interactions. The layout must remain usable from 16:9 landscape screens through wider iPhone landscape screens, with gameplay and important UI inside the browser safe area.

The first player touch after the Unity content has loaded must also unlock browser audio, without adding a separate start button or audible unlock sound.

The first mobile WebGL pass must sustain at least 30 FPS on the agreed baseline phones during normal gameplay. This is an acceptance floor rather than a global 30 FPS cap: WebGL should keep the browser-selected frame rate unless profiling shows that deliberate throttling is necessary to control CPU use, heat, or battery drain.

The baseline phones are a Redmi Note 7 with 4 GB of memory using Chrome on Android, and an iPhone X using Safari on iOS. Both are required for the functional and performance acceptance pass.

The release WebGL build uses native Gzip compression without JavaScript decompression fallback. This keeps the load path compatible with browsers over HTTP or HTTPS and preserves WebAssembly streaming for faster startup. The deployment server must return `Content-Encoding: gzip` for compressed build files and `Content-Type: application/wasm` for WebAssembly files.

The release build is hosted on Cloudflare Pages. Its deployment output must include a `_headers` file that applies the required Gzip and WebAssembly response headers.

The first mobile WebGL pass must keep the existing global Canvas scale mode so the current hand-arranged UI does not shift unpredictably. Any layout issue found in real-device testing should be corrected panel by panel instead of changing the scale behaviour for every UI at once.

Desktop browser and Unity Editor play remain useful compatibility and development paths, but do not substitute for testing the two primary mobile browser targets.
