#!/usr/bin/env python3
# tako:run python3 Tools/WebGL/serve.py
"""
Serve the WebGL build (Builds/WebGL) on http://127.0.0.1:8000/ to play it in a browser.

    python3 Tools/WebGL/serve.py              # like GitHub Pages: no Content-Encoding header;
                                              # the loader unpacks the gzip files itself
    python3 Tools/WebGL/serve.py --gzip       # like a configured host: the .unityweb files go out
                                              # with Content-Encoding: gzip (faster start)
    python3 Tools/WebGL/serve.py --port 8080 --dir Builds/WebGL

Add ?fps to the URL for a frame-rate readout, ?bench for the performance bench
(see Assets/_Project/Scripts/Runtime/Diagnostics/WebBench.cs).
"""
import argparse
import functools
import http.server
import pathlib

ROOT = pathlib.Path(__file__).resolve().parents[2]


class Handler(http.server.SimpleHTTPRequestHandler):
    gzip_header = False

    extensions_map = {
        **http.server.SimpleHTTPRequestHandler.extensions_map,
        ".wasm": "application/wasm",
        ".js": "application/javascript",
        ".svg": "image/svg+xml",
        ".woff": "font/woff",
    }

    def guess_type(self, path):
        # Build/WebGL.wasm.unityweb -> application/wasm, so streaming compilation works with --gzip.
        if self.gzip_header and path.endswith(".unityweb"):
            return super().guess_type(path[: -len(".unityweb")])
        return super().guess_type(path)

    def end_headers(self):
        if self.gzip_header and self.path.split("?")[0].endswith(".unityweb"):
            self.send_header("Content-Encoding", "gzip")
        self.send_header("Cache-Control", "no-cache")
        super().end_headers()

    def log_message(self, fmt, *args):
        pass


def main():
    parser = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    parser.add_argument("--port", type=int, default=8000)
    parser.add_argument("--dir", default=str(ROOT / "Builds/WebGL"))
    parser.add_argument("--gzip", action="store_true", help="send Content-Encoding: gzip for .unityweb files")
    args = parser.parse_args()

    Handler.gzip_header = args.gzip
    handler = functools.partial(Handler, directory=args.dir)
    server = http.server.ThreadingHTTPServer(("127.0.0.1", args.port), handler)
    mode = "Content-Encoding: gzip" if args.gzip else "no Content-Encoding (decompression fallback)"
    print(f"Serving {args.dir} on http://127.0.0.1:{args.port}/  [{mode}]  Ctrl+C to stop")
    try:
        server.serve_forever()
    except KeyboardInterrupt:
        pass


if __name__ == "__main__":
    main()
