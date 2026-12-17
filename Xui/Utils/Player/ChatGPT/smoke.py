"""Run against the local app (pip install playwright pillow; playwright install chromium)."""
import asyncio
import io
import os
import sys
from pathlib import Path

from publish import publish
from mcp import ClientSession
from mcp.client.streamable_http import streamable_http_client
from PIL import Image
from playwright.async_api import async_playwright


async def test(origin):
    dll = Path(__file__).parent / "Forklift/bin/Release/net10.0/Forklift.dll"
    token = os.environ["XUI_PUBLISH_TOKEN"]
    prefix = "Xui.Apps.DemoApp.Pages.Archery."
    archer = publish(origin, token, dll, prefix + "ArcherRange", "desktop")
    forklift = publish(origin, token, dll, prefix + "ForkliftPro", "desktop")
    assert archer != forklift
    assert forklift == publish(origin, token, dll, prefix + "ForkliftPro", "desktop")
    async with streamable_http_client(origin + "/mcp") as (reader, writer, _):
        async with ClientSession(reader, writer) as session:
            await session.initialize()
            tool, = (await session.list_tools()).tools
            assert tool.name == "xui_play"
            missing = await session.call_tool(tool.name, {"build_id": "0" * 64})
            assert missing.isError
            result = await session.call_tool(tool.name, {"build_id": forklift})
            other = await session.call_tool(tool.name, {"build_id": archer})
            assert other.structuredContent == {"build_id": archer}
            assert result.structuredContent == {"build_id": forklift}
            assert not result.isError
            widget, = (await session.read_resource(tool.meta["ui"]["resourceUri"])).contents
            assert widget.meta["ui"]["csp"]["frameDomains"] == [origin]

    async with async_playwright() as pw:
        browser = await pw.chromium.launch(executable_path=os.getenv("CHROMIUM_PATH"))
        page = await browser.new_page(viewport={"width": 900, "height": 640})
        # Establish a secure loopback context before inserting the MCP resource.
        await page.route(origin + "/smoke-widget", lambda route: route.fulfill(content_type="text/html", body=widget.text))
        await page.goto(origin + "/smoke-widget")
        await page.evaluate("""output => window.postMessage({jsonrpc:'2.0',
            method:'ui/notifications/tool-result',params:{structuredContent:output}}, '*')""", result.structuredContent)
        scene = page.frame_locator('iframe[title="Xui Player"]')
        canvas = scene.frame_locator('iframe[title="Xui app preview"]').locator("canvas")
        await scene.locator("#status[hidden], #status:text-matches('Could not start')").wait_for(state="attached", timeout=120000)
        assert await scene.locator("#status").is_hidden(), await scene.locator("#status").text_content()
        await canvas.wait_for()
        before = await canvas.screenshot()
        destination = os.getenv("XUI_CAPTURE")
        if destination:
            Path(destination).write_bytes(before)
        # Track the orange chassis, excluding the moving pedal itself.
        def chassis_x(png):
            image = Image.open(io.BytesIO(png)).convert("RGB")
            xs = [i % image.width for i, pixel in enumerate(image.getdata())
                  if pixel == (211, 151, 56)]
            assert xs, "Forklift chassis missing from rendered scene"
            return sum(xs) / len(xs)

        box = await canvas.bounding_box()
        scale = min(box["width"] / 480, box["height"] / 300)
        x = box["x"] + box["width"] / 2 + (126 - 240) * scale
        y = box["y"] + box["height"] / 2 + (268 - 150) * scale
        await page.mouse.move(x, y)
        await page.mouse.down()
        await page.wait_for_timeout(1200)
        await page.mouse.up()
        after = await canvas.screenshot()
        distance = chassis_x(after) - chassis_x(before)
        assert distance > 12, f"FWD moved the chassis only {distance:.1f} pixels"
        print(f"MCP resource rendered; FWD moved forklift {distance:.1f} pixels.")
        await page.evaluate("""output => window.dispatchEvent(new CustomEvent('openai:set_globals',
            {detail:{globals:{toolOutput:output}}}))""", other.structuredContent)
        await page.wait_for_function("id => document.querySelector('iframe').src.endsWith(id)", arg=archer)
        await scene.locator("#status[hidden]").wait_for(state="attached", timeout=120000)
        assert before != await canvas.screenshot()
        print("Archer Range rendered from its own build ID.")
        await browser.close()


if __name__ == "__main__":
    asyncio.run(test(sys.argv[1] if len(sys.argv) > 1 else "http://127.0.0.1:8000"))
