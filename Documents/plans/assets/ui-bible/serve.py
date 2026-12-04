"""Serve the repo root for the UI bible, with caching off so CSS edits show on reload.

    python Documents/plans/assets/ui-bible/serve.py [port] [--open]

then open http://localhost:8642/Documents/plans/assets/ui-bible/ (--open does it for you). On Windows, double-click
serve.cmd in this folder: it runs the same thing with --open, and closing its window stops the server.
The bible loads sprites and fonts from Assets/ by relative path, so the server root must be the repo root.

It also answers the page's "Download required SS13 assets" panel (ss13_fetch.py does the work):
GET /__ss13/status says what is downloaded and built, and POST /__ss13/download fetches and builds what is missing.
The server listens on 127.0.0.1 only, and a download needs the X-Bible header, which a page on another site can't send.
"""
import functools
import http.server
import json
import pathlib
import sys
import threading
import webbrowser

import ss13_fetch  # in this folder, which python puts on the path when it runs this file

REPO = pathlib.Path(__file__).resolve().parents[4]
PORT = next((int(arg) for arg in sys.argv[1:] if arg.isdigit()), 8642)
OPEN = "--open" in sys.argv[1:]


class Job:
    """The one download-and-build that runs at a time, with the last lines it printed."""

    def __init__(self):
        self.lock = threading.Lock()
        self.state = "idle"  # idle, running, done or failed
        self.message = ""
        self.lines = []

    def log(self, line):
        with self.lock:
            self.lines.append(line)
            del self.lines[:-60]

    def start(self):
        with self.lock:
            if self.state == "running":
                return
            self.state, self.message, self.lines = "running", "", []
        threading.Thread(target=self._run, daemon=True).start()

    def _run(self):
        try:
            state, message = "done", ss13_fetch.run(self.log)["message"]
        except Exception as error:  # the page shows what went wrong
            self.log(f"error: {error}")
            state, message = "failed", str(error)
        with self.lock:
            self.state, self.message = state, message

    def snapshot(self):
        with self.lock:
            return {"state": self.state, "message": self.message, "lines": list(self.lines)}


JOB = Job()


class Server(http.server.ThreadingHTTPServer):
    # On Windows, SO_REUSEADDR lets a second server share a port that is already in use, and the page's requests then
    # reach either one: an older serve.py without the download endpoints could keep answering. Elsewhere it only
    # allows rebinding a port that is closing, which is wanted.
    allow_reuse_address = sys.platform != "win32"


class NoCacheHandler(http.server.SimpleHTTPRequestHandler):
    def end_headers(self):
        self.send_header("Cache-Control", "no-store")
        super().end_headers()

    def log_message(self, fmt, *args):
        pass

    def _send_status(self, code):
        body = json.dumps({**ss13_fetch.status(), "job": JOB.snapshot()}).encode()
        self.send_response(code)
        self.send_header("Content-Type", "application/json")
        self.send_header("Content-Length", str(len(body)))
        self.end_headers()
        self.wfile.write(body)

    def do_GET(self):
        if self.path.split("?")[0] == "/__ss13/status":
            self._send_status(200)
        else:
            super().do_GET()

    def do_POST(self):
        if self.path.split("?")[0] != "/__ss13/download":
            self.send_error(404)
            return
        host = self.headers.get("Host", "")
        origin = self.headers.get("Origin")
        local = host.split(":")[0] in ("localhost", "127.0.0.1")
        if self.headers.get("X-Bible") != "1" or not local or (origin and origin != f"http://{host}"):
            self.send_error(403)
            return
        JOB.start()
        self._send_status(202)


if __name__ == "__main__":
    handler = functools.partial(NoCacheHandler, directory=str(REPO))
    try:
        server = Server(("127.0.0.1", PORT), handler)
    except OSError as error:
        # Most often an older serve.py still running: it has no download endpoints, so the page can't use it.
        sys.exit(f"Can't listen on port {PORT} ({error}). An older serve.py may still be running: close it, or pass another port.")
    url = f"http://localhost:{PORT}/Documents/plans/assets/ui-bible/"
    with server:
        print(f"UI bible: {url}  (serving {REPO})", flush=True)
        if OPEN:
            webbrowser.open(url)  # the socket is bound, so the page's first request waits for serve_forever
        server.serve_forever()
