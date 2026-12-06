# Authoring Xui documentation

Follow the [repository instructions](../../AGENTS.md). Use [README.md](README.md)
for builder commands and implementation details. Read [Apps guidance](../Apps/AGENTS.md)
before changing DemoApp and [Tests guidance](../Tests/AGENTS.md) before changing tests.

## Audience and purpose

Teach developers to build Xui apps by hand in C#. Help a reader acquire a concrete
skill: compose a page, navigate, handle input, draw a view, or test behavior. Write
for someone using Xui, not someone maintaining the documentation generator.

Also serve coding assistants that read the published `index.md` directly. Give
humans and bots the same explanations, code, prerequisites, and limitations.
Keep the article useful without JavaScript, an interactive demo, or an image.

- Use active voice and direct instructions: "Override `RenderCore`" and "Call
  `InvalidateRender` after changing the color." Name the object that acts.
- Start with what the reader will build or learn. Introduce concepts when the
  example needs them, then explain why the relevant code works.
- Use plain language, short paragraphs, and descriptive headings. Explain a new
  term before relying on it. Prefer concrete behavior over marketing claims.
- Show a small working example and explain its decisions. Avoid API inventories,
  copied XML documentation, and long framework histories; link to the API for
  exhaustive signatures.
- State the expected result and what the reader can change or try. Explain
  important failure cases, cleanup, and platform differences where they apply.
- Treat manual app development as the main path. Do not turn each article into
  an AI-prompt tutorial or repeat the Getting Started installation steps.
- Link to prerequisites when the reader actually needs them. Use a focused next
  step or Reference link; do not end every section with Getting Started links.
- Keep documentation infrastructure out of the lesson. Explain the example's
  Xui behavior, not Roslyn extraction, iframe loading, or developer-menu plumbing.
  Do not add a generic "embed this demo in your app" section to every article.

## Verify the feature before teaching it

Use the implementation, working examples, and tests as evidence. Read the actual
Core or ToolKit API and the relevant runtime implementations before writing code
or making support claims. Follow the scoped instructions for those source areas.

- Treat [Reference](Content/docs/reference/index.md) as the planned curriculum,
  not proof that every listed feature exists or works on every platform.
- Use BlankApp for the generated starter's structure and DemoApp for demonstrated
  behavior. Check the template recipes and template tests for `dotnet new` claims.
- Distinguish the repository version from a released package. Preserve accurate
  release caveats; do not claim a package or command works without checking it.
- State experimental status and relevant backend limitations, especially for
  GPU rendering, native accessibility, text input, and platform lifecycle.
- Distinguish desktop phone emulation from a native mobile runtime. A browser or
  emulator check does not establish native platform parity.
- Use `NFloat` or `nfloat` for UI geometry. Respect view lifecycle, invalidation,
  event routing, and resource ownership in examples. Keep input/render hot paths
  allocation-conscious.
- Do not invent missing APIs to complete an article. Teach the supported path,
  explain a concrete limitation, or leave the topic planned with a clear handoff.
  Avoid unrelated framework changes while authoring a guide.

## Article files and links

Create each guide at `Content/docs/<topic>/<slug>/index.md`, or a single-level
slug when appropriate. Use lowercase, hyphen-separated URL segments. Keep images
and other authored assets beside the article. Edit source files, never copies in
`bin/`, generated API output, or deployment directories. Write new guides here,
not in the legacy `www/docs` collection.

Use one `#` title that matches the navigation title. Use `##` for the main steps
or concepts and `###` for their subdivisions. A useful article usually includes:

1. The outcome and any specific prerequisites.
2. The smallest example that demonstrates the skill.
3. An explanation of the important code and expected behavior.
4. Relevant variations, limitations, or cleanup.
5. A useful next article or API link.

Adapt that structure to the lesson; do not add empty or repetitive sections just
to follow a template. Label incomplete fragments clearly. Keep runnable examples
complete enough to compile, with required usings and explicit dependencies.

Author cross-article links to Markdown files, relative to the article:

```markdown
[Reference](../../reference/index.md)
[Drawing state](../fundamentals/index.md#drawing-state)
![Describe what the diagram demonstrates](diagram.svg)
```

The HTML builder rewrites article links to directory URLs. Published Markdown
retains `.md` links, so bots can follow them without scraping HTML. Check the
relative path from the actual article folder; do not copy a path blindly from
another article. Avoid hardcoded localhost URLs and deployment-root assumptions.

Use language-tagged fences such as `csharp` and `sh`. Prefer ordinary Markdown
for prose, lists, and tables. Use existing shared styling for examples rather
than introducing per-article HTML layouts or JavaScript. Explain images and demo
interactions in text; do not hide required instructions in hover states.

## Compiled snippets and live demos

Use the existing [Canvas fundamentals article](Content/docs/canvas/fundamentals/index.md)
and [Example1.cs](../Apps/DemoApp/Docs/Canvas/Fundamentals/Example1.cs) as the working
pattern. Keep reusable documentation examples under
`Xui/Apps/DemoApp/Docs/<Topic>/...`. These sources compile into both DemoApp and the
docs builder. Keep them platform-independent; the builder references
Core, Core.DI, Fonts, ToolKit.UI, Software, and Test, and runs the CompileTime
shader analyzer. Add explicit dependencies if an example needs more. The SVG
preview activates the view in a test window with deterministic device services,
then removes it to run deactivation cleanup.

To include code, place an ordinary Markdown link in its own top-level paragraph:

```markdown
[Example 1](../../../../../Apps/DemoApp/Docs/Canvas/Fundamentals/Example1.cs#CanvasFundamentals)
```

That exact relative path applies to `docs/canvas/fundamentals/index.md`. The
fragment names a unique `#region`. Include required usings and complete C#
declarations inside the region. Omit the fragment to include the whole file.
Roslyn extracts and formats the source; the site applies C# syntax highlighting.
Do not manually copy the same example into a fenced block in the article.

The link remains visible and opens the source when someone reads the authored
Markdown in VS Code or source control. The builder expands it in both HTML and
published Markdown. Inline links inside prose, links inside code fences or
comments, images, and external links do not act as source includes.

To show a demo beside its snippet:

1. Add the compiled view and its named region under `DemoApp/Docs`.
2. Register a stable demo ID, title, source path, region name, and view factory in
   [DocumentationDemos.cs](../Apps/DemoApp/Docs/DocumentationDemos.cs). Source paths
   in this catalog are relative to `DemoApp/Docs`.
3. Add one real source comment outside the region that identifies the catalog ID:

   ```csharp
   // xui-demo: canvas/fundamentals/example1
   #region CanvasFundamentals
   // Required usings and the complete view declaration belong here.
   #endregion
   ```

4. Link to that source and region from the article. The whole-file link also
   selects the demo. Another region in the same file produces code only.
5. Expose the example in DemoApp's developer-unlocked **Docs & Demos** section on
   desktop and mobile, following the existing gallery wrapper and menu entries.
   Keep it hidden until **Developer & preview** is enabled.

The marker is a C# comment, not a custom `#pragma`. Its ID must exist in the
catalog, and its source must match the registration. Without the marker, a source
include produces code only. Do not reintroduce invisible HTML-comment includes.

The builder creates a deterministic 400 by 600 SVG from the registered view and
adds the Start demo control. The browser runs that same view in place. Put useful
content in the initial frame, handle resizing, and keep the example focused on
one skill. Do not invent an SVG stand-in for an unsupported renderer; explain the
limitation and choose an honest supported presentation for that example.

Supported demos also offer **Edit in VSCode Web**, opening the bundled static
playground. The workspace exporter uses the original complete source file and
the catalog's actual view type, so retain its namespace and keep the example
self-contained. Do not copy snippets into a separate playground source tree or
hand-maintain editor URLs in articles. The browser compiler currently omits
shader generation; the GPU triangle consequently has no editor action.
`dotnet run --project Xui/Docs -- players <directory>` exports these workspaces
without generating API pages or publishing WASM. Normal docs builds include the
editor at `playground/`; no deployment URL configuration is required. See README
for prerequisites and the optional `XUI_PLAYGROUND_URL` override.

The builder embeds `DemoApp/Docs/**/*.cs` and `Docs/Content/**/*.cs` at compilation.
For source elsewhere, add an `EmbeddedResource` in `Xui.Docs.csproj` with logical
name `SnippetSources/<repository-relative-path>`. Keep the compiled view and
extracted source consistent. Missing sources, regions, or invalid demo metadata
must fail generation rather than silently produce an empty example.

Published `index.md` includes the extracted code and asset links. Generated demo
`.cs` and `.svg` files sit beside it. Keep those generated files out of source
control; edit the original C# instead. The raw Markdown reader must be able to
understand what the demo does without running it.

When a lesson benefits from a local example command, keep it short. For the
existing Canvas example, use:

```sh
git clone https://github.com/xuiapps/sdk.git
cd sdk
dotnet run --project Xui/Apps/DemoApp/DemoApp.Desktop.csproj -- --demo canvas/fundamentals/example1
```

Replace the demo ID for a new example. Avoid a long explanation of repository
menus and browser query parameters in the reader-facing article.

## Update the table of contents

Update both navigation and Reference when publishing an article:

1. Add the article's `index.md` and finish its content.
2. Add one entry to [Content/docs/navigation.json](Content/docs/navigation.json)
   under the appropriate topic group. Set the group's `category` to its broad
   section (for example, `Graphics and 3D`). Set `file` relative to `Content/docs`,
   `title` to the article title, and `description` to a short learning outcome.
   For example:

   ```json
   {
     "file": "canvas/fundamentals/index.md",
     "title": "Canvas fundamentals",
     "description": "Draw a view with Canvas, inspect its C# source and SVG, and run the same example interactively."
   }
   ```

3. Replace the matching planned title in
   [Reference](Content/docs/reference/index.md) with a relative Markdown link.
   Keep its scope description accurate. Update the introduction's availability
   statement as articles ship; do not leave it claiming only the first two exist.
   Also add the article to its topic overview's linked table of contents.
4. Keep Getting Started first and Reference second in the sidebar. Follow the
   curriculum's category and topic order after them. The sidebar displays each
   category as a heading and each topic as an expandable row with a chevron.
   Reference uses the same categories as second-level headings and topics as
   third-level headings. If you change headings or order, update its nested
   Contents list and anchor links too.
   Give each topic an authored overview at `<topic>/index.md` with a short
   introduction and a linked article list. Set the group's `file` to that path
   and register the overview as the first entry in its `pages`. Link Reference's
   topic heading to this overview. Clicking a topic opens it; clicking an article
   opens that article and expands its heading links. Clicking a selected row
   toggles it. The builder derives heading labels and anchors from the rendered
   Markdown (`##` through `######`), so never maintain a separate heading list.
5. Leave unpublished topics as plain planned titles in Reference. Do not create
   dead links or sidebar entries for nonexistent articles. Register each finished
   article exactly once; merely creating Markdown does not generate its HTML page.

Aim for **4-7 root sections and 4-7 articles per topic**. Apply the same guideline
to the number of child topics when a section needs another level. Treat these
numbers as a recommendation, not a quota: never add filler articles or split a
coherent lesson merely to meet a count. Getting Started and Reference remain
entry points above the grouped curriculum.

Review the taxonomy as articles accumulate, like a team revisiting its scope.
Near the lower end, consolidate small related groups when that makes topics
easier to find. Near the upper end, identify meaningful subtopics and introduce
deeper hierarchy instead of extending a flat list indefinitely. Keep a small
distinct group when merging would obscure its purpose. Use developer tasks and
skills to name groups, and keep the sidebar and Reference hierarchy in sync.

Preserve established slugs and anchors when possible. Update incoming links if
you move a page. Do not create a new article that duplicates an existing scope
without explaining how the two lessons differ.

`LlmIndex.cs` discovers published article Markdown and builds the single root
`llms.txt`. Do not hand-edit its generated output or create a separate docs index
for bots. Use ASCII article titles because the root index rejects non-ASCII text;
this restriction does not require ASCII-only article bodies. Inspect the root
map after generation and confirm that the new Markdown URL appears.

## Validate and hand off

Run commands from the repository root. Read the article's HTML and its published
`index.md`; source Markdown alone cannot verify extraction, links, or rendering.

```sh
# Build the site once, or start a preview that rebuilds on changes.
dotnet run --project Xui/Docs
dotnet watch --project Xui/Docs --no-hot-reload

# Check the documentation builder and examples.
dotnet test Xui/Tests/Docs/Xui.Tests.Docs.csproj -c Release

# Check the served site and live examples with the repository browser tests.
node Xui/Runtime/Browser/browser-tests/docs.mjs http://localhost:5080
```

Choose the build or watch command; do not start a second server when one already
runs. Use Release for test builds while the Debug watcher runs to avoid competing
for staged inputs. See README for required API-analysis workloads and browser-test
setup. Do not run full solution builds for ordinary article edits.

For prose-only changes, generate and inspect the affected pages and links; do not
add tests that merely assert prose. For snippet, generator, or demo changes, run
the relevant docs tests and browser checks. Add meaningful behavior coverage when
an example needs it. Keep docs tests under `Xui/Tests/Docs`, not beside the builder.
Review generated SVG differences; do not accept changed figures just because a
test generated them.

Check narrow and wide layouts, code readability, and the static SVG. For a live
example, verify loading, interaction, closing, and launching the matching ID.
Shared documentation source changes refresh the WASM cache automatically; other
DemoApp changes require an explicit `--wasm` rebuild. Do not claim a platform or
command was tested when it was only inspected.

When article work is delegated, give each author distinct article folders and
example files. Coordinate edits to `navigation.json`, Reference, the shared demo
catalog, and desktop/mobile menus through one integration owner. Authors should
report proposed shared entries, validated behavior, commands run, and unresolved
support gaps. Integrate and validate the assembled site before treating the
curriculum as complete. Do not overwrite another author's work.
