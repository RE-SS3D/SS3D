#!/usr/bin/env python3
"""Serves the Sound Bible so it can read and save sfx-choices.json beside it.

    python3 Tools/sound-bible/serve.py [--port 8765] [--no-browser]

Serves the repository root on 127.0.0.1 (the page plays clips from Assets/Art/Sound/), opens the page,
and accepts a PUT of Tools/sound-bible/sfx-choices.json, the only file it writes. Standard library only.
"""
import argparse, functools, http.server, json, os, socket, sys, webbrowser

HERE = os.path.dirname(os.path.abspath(__file__))
REPO = os.path.dirname(os.path.dirname(HERE))
PAGE = "/Tools/sound-bible/index.html"
CHOICES_URL = "/Tools/sound-bible/sfx-choices.json"
CHOICES_PATH = os.path.join(HERE, "sfx-choices.json")
MAX_BYTES = 4 * 1024 * 1024


class Handler(http.server.SimpleHTTPRequestHandler):
    def end_headers(self):
        if self.path.split("?")[0] in (PAGE, CHOICES_URL):
            self.send_header("Cache-Control", "no-store")
        super().end_headers()

    def do_PUT(self):
        if self.path.split("?")[0] != CHOICES_URL:
            self.send_error(403, "Only sfx-choices.json can be written")
            return
        length = int(self.headers.get("Content-Length") or 0)
        if not 0 < length <= MAX_BYTES:
            self.send_error(413, "Bad size")
            return
        body = self.rfile.read(length)
        try:
            data = json.loads(body.decode("utf-8"))
            if data.get("format") != "ss3d-sound-bible/choices" or not isinstance(data.get("events"), dict):
                raise ValueError("not a Sound Bible choices file")
        except (ValueError, UnicodeDecodeError) as e:
            self.send_error(400, str(e))
            return
        tmp = CHOICES_PATH + ".tmp"
        with open(tmp, "w", encoding="utf-8", newline="\n") as f:
            f.write(json.dumps(data, indent=2, ensure_ascii=False) + "\n")
        os.replace(tmp, CHOICES_PATH)
        self.send_response(204)
        self.end_headers()

    def log_message(self, fmt, *args):
        if self.command == "PUT" or not str(args[1] if len(args) > 1 else "").startswith(("2", "3")):
            sys.stderr.write("%s\n" % (fmt % args))


def free_port(start):
    for port in range(start, start + 20):
        with socket.socket() as s:
            if s.connect_ex(("127.0.0.1", port)) != 0:
                return port
    raise SystemExit("no free port")


def main():
    ap = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    ap.add_argument("--port", type=int, default=8765)
    ap.add_argument("--no-browser", action="store_true")
    args = ap.parse_args()
    port = free_port(args.port)
    server = http.server.ThreadingHTTPServer(("127.0.0.1", port), functools.partial(Handler, directory=REPO))
    url = f"http://127.0.0.1:{port}{PAGE}"
    print(f"Sound Bible: {url}\nSaving to {CHOICES_PATH}\nCtrl+C to stop.")
    if not args.no_browser:
        webbrowser.open(url)
    try:
        server.serve_forever()
    except KeyboardInterrupt:
        pass


if __name__ == "__main__":
    main()
