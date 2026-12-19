"""Browser smoke test. Run with Python Playwright and Chromium installed."""
from functools import partial
from http.server import SimpleHTTPRequestHandler, ThreadingHTTPServer
import os
from pathlib import Path
from tempfile import TemporaryDirectory
from threading import Thread

from playwright.sync_api import expect, sync_playwright

root = Path(__file__).resolve().parents[3]
assets = root / "Xui/Docs/Assets"
server = ThreadingHTTPServer(("127.0.0.1", 0), partial(SimpleHTTPRequestHandler, directory=assets))
Thread(target=server.serve_forever, daemon=True).start()
try:
    with TemporaryDirectory() as temp, sync_playwright() as pw:
        browser = pw.chromium.launch(executable_path=os.getenv("CHROMIUM"))
        page = browser.new_page(viewport={"width": 1120, "height": 650})
        page.goto(f"http://127.0.0.1:{server.server_port}/harness/")
        expect(page.locator("code")).to_contain_text("class CounterPage")
        page.locator("#panel").get_by_text("WelcomePage.cs").click()
        expect(page.locator("code")).to_contain_text("class WelcomePage")
        page.get_by_title("CounterPage.cs", exact=True).last.click()
        expect(page.locator("code")).to_contain_text("class CounterPage")
        expect(page.locator(".tab")).to_have_count(2)
        output = root / "artifacts/harness.png"
        output.parent.mkdir(exist_ok=True)
        page.screenshot(path=output)

        folder = Path(temp, "MyApp")
        for directory in ["Core", "Kit"]:
            (folder / directory).mkdir(parents=True)
            (folder / directory / "View.cs").write_text(f"class {directory}View {{}}")
        page.locator("#folder").set_input_files(folder)
        expect(page.locator(".tab")).to_have_count(0)
        for directory in ["Core", "Kit"]:
            branch = page.locator("details").filter(has=page.get_by_text(directory, exact=True))
            branch.locator("summary").click()
            branch.get_by_text("View.cs").click()
            expect(page.locator("code")).to_have_text(f"class {directory}View {{}}")
        expect(page.locator(".tab")).to_have_count(2)
        page.get_by_role("button", name="Close Kit/View.cs").click()
        expect(page.locator("code")).to_have_text("class CoreView {}")
        page.get_by_role("button", name="Open documents", exact=True).click()
        expect(page.locator("#panel")).to_have_text("Core/View.cs")
        page.set_viewport_size({"width": 390, "height": 700})
        page.locator("#panel button").click()
        expect(page.locator("aside")).to_be_hidden()
        page.get_by_role("button", name="Close Core/View.cs").click()
        expect(page.locator("article")).to_contain_text("Select a file")
        browser.close()
finally:
    server.shutdown()
