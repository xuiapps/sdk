// Contributions are trusted modules supplied by the host. A workspace contains data only.
export class Registry {
    panels = new Map();
    viewers = new Map();

    register(plugin) {
        for (const [kind, contributions] of [["panels", plugin.panels], ["viewers", plugin.viewers]]) {
            for (const entry of contributions ?? []) {
                if (this[kind].has(entry.id)) throw new Error("Duplicate contribution: " + entry.id);
                this[kind].set(entry.id, entry);
            }
        }
    }

    viewer(file) {
        return [...this.viewers.values()].find(viewer => viewer.accepts(file));
    }
}

export function treeOf(files) {
    const root = new Map();
    for (const file of files) {
        let children = root;
        const parts = file.path.split("/");
        for (const part of parts.slice(0, -1)) {
            if (!children.has(part)) children.set(part, new Map());
            children = children.get(part);
        }
        children.set(parts.at(-1), file);
    }
    return root;
}

function row(label, action, selected) {
    const button = document.createElement("button");
    button.className = "file";
    button.textContent = label;
    button.title = label;
    if (selected) button.setAttribute("aria-current", "true");
    button.onclick = action;
    return button;
}

function showFiles(parent, children, prefix, ctx) {
    const entries = [...children].sort(([a, x], [b, y]) =>
        Number(y instanceof Map) - Number(x instanceof Map) || a.localeCompare(b));
    for (const [name, child] of entries) {
        const path = prefix + name;
        if (!(child instanceof Map)) {
            parent.append(row(name, () => ctx.open(child), ctx.active === child));
            continue;
        }
        const folder = document.createElement("details");
        const summary = document.createElement("summary");
        summary.textContent = name;
        const branch = document.createElement("div");
        folder.append(summary, branch);
        const expand = () => {
            if (!branch.childElementCount) showFiles(branch, child, path + "/", ctx);
        };
        if (ctx.expanded.has(path)) {
            folder.open = true;
            expand();
        }
        folder.ontoggle = () => {
            if (!folder.isConnected) return;
            if (folder.open) { ctx.expanded.add(path); expand(); }
            else ctx.expanded.delete(path);
        };
        parent.append(folder);
    }
}

export const workspacePlugin = {
    panels: [
        { id: "files", title: "Files", icon: "▤", render: (el, ctx) => showFiles(el, ctx.tree, "", ctx) },
        { id: "documents", title: "Open documents", icon: "▱", render(el, ctx) {
            for (const file of ctx.tabs) el.append(row(file.path, () => ctx.open(file), ctx.active === file));
            if (!ctx.tabs.length) el.textContent = "No open documents.";
        } }
    ]
};

const keywords = /("(?:\\.|[^"\\])*"|'(?:\\.|[^'\\])*'|\/\/[^\n]*|\b(?:using|namespace|public|private|class|static|sealed|new|return|var|void|protected|override|int|string|this|const|function|export|import|from|true|false)\b)/g;

export const sourcePlugin = {
    viewers: [{ id: "source", accepts: () => true, async render(el, file) {
        if (file.size > 512 * 1024) { el.textContent = "Source preview supports files up to 512 KiB."; return; }
        const content = await file.read();
        if (/[\x00-\x08\x0e-\x1f]/.test(content)) { el.textContent = "Binary file • no source preview."; return; }
        const lines = content.replace(/\r\n?/g, "\n").split("\n");
        const pre = document.createElement("pre");
        const gutter = document.createElement("div");
        gutter.className = "gutter";
        gutter.setAttribute("aria-hidden", "true");
        gutter.textContent = lines.map((_, i) => i + 1).join("\n");
        const code = document.createElement("code");
        // Bound DOM work for generated files.
        if (content.length > 80000) code.textContent = content;
        else for (const [i, token] of lines.join("\n").split(keywords).entries()) {
            if (!(i % 2)) { code.append(token); continue; }
            const span = document.createElement("span");
            span.className = token.startsWith("//") ? "comment" : /^["']/.test(token) ? "literal" : "keyword";
            span.textContent = token;
            code.append(span);
        }
        pre.append(gutter, code);
        el.append(pre);
    } }]
};
