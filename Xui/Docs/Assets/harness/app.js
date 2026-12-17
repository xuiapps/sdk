import { Registry, workspacePlugin, sourcePlugin, treeOf } from "./plugins.js";

const $ = selector => document.querySelector(selector);
const registry = new Registry();
registry.register(workspacePlugin);
registry.register(sourcePlugin); // Text fallback follows any specialized viewers.
const state = { tabs: [], active: null, expanded: new Set(), tree: new Map(), open };
let panelId = "files";
let panelVisible = window.innerWidth > 640;
const scroll = new Map();

function refreshPanel() {
    const contribution = registry.panels.get(panelId);
    document.body.classList.toggle("panel-hidden", !panelVisible);
    $("aside h2").textContent = contribution.title;
    $("#panel").replaceChildren();
    contribution.render($("#panel"), state);
    for (const button of $("nav").children)
        button.setAttribute("aria-pressed", String(panelVisible && button.dataset.id === panelId));
}

for (const panel of registry.panels.values()) {
    const button = document.createElement("button");
    button.textContent = panel.icon;
    button.title = panel.title;
    button.setAttribute("aria-label", panel.title);
    button.dataset.id = panel.id;
    button.onclick = () => {
        panelVisible = panel.id !== panelId || !panelVisible;
        panelId = panel.id;
        refreshPanel();
    };
    $("nav").append(button);
}

function rememberScroll() {
    if (state.active) scroll.set(state.active, [$("article").scrollLeft, $("article").scrollTop]);
}

function open(file) {
    rememberScroll();
    if (!state.tabs.includes(file)) state.tabs.push(file);
    state.active = file;
    if (window.innerWidth <= 640) panelVisible = false;
    render();
}

function close(file) {
    const index = state.tabs.indexOf(file);
    state.tabs.splice(index, 1);
    scroll.delete(file);
    if (state.active === file) state.active = state.tabs[Math.max(0, index - 1)];
    else rememberScroll();
    render();
}

async function render() {
    refreshPanel();
    const file = state.active;
    $("#tabs").replaceChildren();
    for (const item of state.tabs) {
        const tab = document.createElement("div");
        tab.className = item === file ? "tab active" : "tab";
        const select = document.createElement("button");
        select.textContent = item.path.split("/").at(-1);
        select.title = item.path;
        select.setAttribute("aria-pressed", String(item === file));
        select.onclick = () => open(item);
        const remove = document.createElement("button");
        remove.textContent = "×";
        remove.setAttribute("aria-label", "Close " + item.path);
        remove.onclick = () => close(item);
        tab.append(select, remove);
        $("#tabs").append(tab);
        if (item === file) tab.scrollIntoView({ block: "nearest", inline: "nearest" });
    }
    $("#path").textContent = file?.path.replaceAll("/", "  /  ") ?? "";
    $("#status").textContent = file ? "Read-only" : "";
    const page = document.createElement("div");
    $("article").replaceChildren(page);
    if (!file) { page.textContent = "Select a file to open it here."; return; }
    try { await registry.viewer(file).render(page, file); }
    catch { page.textContent = "Could not read this file. Reopen its folder and try again."; }
    if (page.isConnected) $("article").scrollTo(...(scroll.get(file) ?? [0, 0]));
}

function workspace(name, files) {
    $("#project").textContent = name;
    state.tree = treeOf(files);
    state.expanded.clear();
    state.tabs = [];
    state.active = null;
    scroll.clear();
    panelId = "files";
    panelVisible = true;
    render();
}

$("#open").onclick = () => $("#folder").click();
$("#folder").onchange = event => {
    const files = Array.from(event.target.files);
    if (!files.length) return;
    const root = files[0].webkitRelativePath.split("/")[0];
    workspace(root, files.filter(f => !f.webkitRelativePath.split("/").slice(1,-1).includes(".git")).map(f => ({
        path: f.webkitRelativePath.slice(root.length + 1), size: f.size, read: () => f.text()
    })));
    event.target.value = "";
};

const samples = ["CounterPage.cs", "WelcomePage.cs", "Application.cs"].map(path => ({
    path, size: 0, read: async () => {
        const response = await fetch("./samples/" + path + ".txt");
        if (!response.ok) throw new Error("Sample unavailable");
        return response.text();
    }
}));
workspace("BlankApp", samples);
open(samples[0]);
