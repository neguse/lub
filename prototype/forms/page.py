#!/usr/bin/env python3
# Throwaway. Opens a page that `lub export web` wrote in headless chromium (WebGPU on swiftshader), waits, takes a picture of it, and prints what the
# console said. The flags are those of tests/lub-test/Tests/Web.cs. Needs the playwright package of Python, and a chromium (CHROMIUM_PATH names it).
#   lub export web samples/26_renderer3d/RendererDemo26.csproj -o <dir>
#   python3 prototype/forms/page.py <dir> <out.png> [seconds]
import functools, http.server, os, sys, threading, time
from playwright.sync_api import sync_playwright

root, out = sys.argv[1], sys.argv[2]
seconds = float(sys.argv[3]) if len(sys.argv) > 3 else 8
class Handler(http.server.SimpleHTTPRequestHandler):
    def __init__(self, *a, **k): super().__init__(*a, directory=root, **k)
    def log_message(self, *a): pass
    def do_GET(self):
        # A browser asks for this by itself
        if self.path == "/favicon.ico": self.send_response(204); self.end_headers()
        else: super().do_GET()
handler = Handler
server = http.server.ThreadingHTTPServer(("127.0.0.1", 0), handler)
threading.Thread(target=server.serve_forever, daemon=True).start()
candidates = [os.environ.get("CHROMIUM_PATH"), "/usr/bin/chromium", "/usr/bin/google-chrome"]
executable = next((p for p in candidates if p and os.path.exists(p)), None)
lines, errors = [], []
with sync_playwright() as p:
    browser = p.chromium.launch(executable_path=executable, headless=True, args=[
        "--enable-unsafe-webgpu", "--enable-features=Vulkan,WebGPU", "--use-vulkan=swiftshader", "--use-angle=swiftshader",
        "--disable-vulkan-fallback-to-gl-for-testing", "--disable-audio-output", "--no-sandbox"])
    page = browser.new_page(viewport={"width": 640, "height": 360})
    page.on("console", lambda m: (errors if m.type == "error" else lines).append(m.text))
    page.on("pageerror", lambda e: errors.append("page error: " + str(e)))
    page.goto(f"http://127.0.0.1:{server.server_address[1]}/index.html")
    time.sleep(seconds)
    page.screenshot(path=out)
    status = page.locator("#status").text_content() if page.locator("#status").count() else ""
    browser.close()
server.shutdown()
print(f"status: {status!r}")
print(f"{len(lines)} lines, {len(errors)} errors")
for line in lines[:40]: print("  " + line[:300])
for line in errors[:40]: print("  ERROR " + line[:600])
