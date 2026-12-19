"""Verify a self-contained Xui DemoApp publish through the MCP widget."""
import asyncio
import os
import sys
from pathlib import Path

from mcp import ClientSession
from mcp.client.streamable_http import streamable_http_client
from playwright.async_api import async_playwright

from publish import publish


async def test(root):
    origin = os.environ["XUI_PUBLIC_ORIGIN"]
    build = publish(origin, os.environ["XUI_PUBLISH_TOKEN"], root)
    async with streamable_http_client(origin + "/mcp") as (reader, writer, _):
        async with ClientSession(reader, writer) as session:
            await session.initialize()
            tool, = (await session.list_tools()).tools
            result = await session.call_tool("xui_play", {"build_id": build})
            assert result.structuredContent == {"build_id": build}
            widget, = (await session.read_resource(tool.meta["ui"]["resourceUri"])).contents

    async with async_playwright() as pw:
        browser = await pw.chromium.launch(executable_path=os.getenv("CHROMIUM_PATH"))
        page = await browser.new_page()
        requests = []
        page.on("request", lambda request: requests.append(request.url))
        await page.route(origin + "/smoke-widget", lambda route: route.fulfill(content_type="text/html", body=widget.text))
        await page.goto(origin + "/smoke-widget")
        await page.evaluate("""output => window.postMessage({jsonrpc:'2.0',
            method:'ui/notifications/tool-result',params:{structuredContent:output}}, '*')""", result.structuredContent)
        scene = page.frame_locator('iframe[title="Xui Player"]')
        await scene.locator("#xui-canvas").wait_for()
        frame = next(frame for frame in page.frames if "/sites/" in frame.url)
        await frame.wait_for_function("globalThis.xuiBrowserStats?.renderFps > 0", timeout=60000)
        if os.getenv("XUI_CAPTURE"):
            await scene.locator("#xui-canvas").screenshot(path=os.environ["XUI_CAPTURE"])
        assert any("/sites/" + build + "/_framework/dotnet.native" in url for url in requests)
        assert not any(url.startswith(origin + "/runtime/") for url in requests)
        print("Rendered DemoApp with bundled runtime:", build)
        await browser.close()


if __name__ == "__main__":
    asyncio.run(test(Path(sys.argv[1])))
