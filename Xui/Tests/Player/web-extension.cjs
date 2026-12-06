// Executed inside VS Code's browser extension host, with no C# tools installed.
const vscode = require('vscode');
const check = (condition, message) => { if (!condition) throw new Error(message); };
const flatten = tree => [tree, ...(tree.children ?? []).flatMap(flatten)];
const waitFor = async (condition, message) => {
    const until = Date.now() + 20000;
    while (Date.now() < until) { if (await condition()) return; await new Promise(resolve => setTimeout(resolve, 100)); }
    throw new Error(message);
};

exports.run = async function () {
    check(vscode.env.uiKind === vscode.UIKind.Web, 'Test must run in browser VS Code');
    check(!vscode.extensions.getExtension('ms-dotnettools.csharp'), 'C# tools must not be installed');
    const extension = vscode.extensions.getExtension('xuiapps.xui-player');
    check(extension, 'Xui Player must be installed');
    const api = await extension.activate();
    await vscode.commands.executeCommand('xui.projects.focus');
    const projects = await api.listProjects();
    check(projects.length === 1 && projects[0].label === 'MyApp.Counter', 'Discover example in Players sidebar');
    // Two configurations must launch directly from their row, without a project picker.
    const root = vscode.workspace.workspaceFolders[0].uri;
    const folder = vscode.Uri.joinPath(root, 'SecondPlayer');
    const configUri = vscode.Uri.joinPath(folder, 'xui.player.json');
    const source = new TextDecoder().decode(await vscode.workspace.fs.readFile(vscode.Uri.joinPath(root, 'Counter.cs')));
    await vscode.workspace.fs.createDirectory(folder);
    await vscode.workspace.fs.writeFile(vscode.Uri.joinPath(folder, 'Counter.cs'), new TextEncoder().encode(source.replace('namespace MyApp;', 'namespace SecondApp;')));
    await vscode.workspace.fs.writeFile(configUri, new TextEncoder().encode(JSON.stringify({ entryType: 'SecondApp.Counter', sources: ['*.cs'], mode: 'desktop' })));
    const choices = await api.listProjects();
    check(choices.length === 2, 'Discover newly created player configuration');
    const second = choices.find(project => project.label === 'SecondApp.Counter');
    const selected = await vscode.commands.executeCommand('xui.preview.runProject', second);
    check(selected.status === 'running' && flatten(selected.tree).some(v => v.type === 'SecondApp.Counter'), 'Inline play must run the selected configuration');
    await vscode.workspace.fs.writeFile(configUri, new TextEncoder().encode('{invalid'));
    check((await api.listProjects()).some(project => project.uri.toString() === configUri.toString() && project.error), 'Invalid settings stay visible with an error');
    await vscode.workspace.fs.delete(folder, { recursive: true });
    check((await api.listProjects()).length === 1, 'Deleted players disappear');
    const result = await api.run(projects[0]);
    check(result.status === 'running', JSON.stringify(result));
    const tree = await api.inspect();
    check(flatten(tree).some(v => v.id === 'Increment'), 'User DLL must render in the webview');
    check((await api.screenshot()).startsWith('data:image/png;base64,'), 'Screenshot bridge');

    const files = await vscode.workspace.findFiles('**/Counter.cs');
    const document = await vscode.workspace.openTextDocument(files[0]);
    const original = document.getText();
    const setText = async text => {
        const edit = new vscode.WorkspaceEdit();
        edit.replace(document.uri, new vscode.Range(document.positionAt(0), document.positionAt(document.getText().length)), text);
        check(await vscode.workspace.applyEdit(edit), 'Apply source edit');
    };
    const textWithCount = count => original.replace('Text = "0"', `Text = "${count}"`);
    const buttonText = async () => flatten(await api.inspect()).find(v => v.id === 'Increment')?.text;
    const waitForCount = value => waitFor(async () => api.status().status === 'running' && await buttonText() === value, `Saved edit ${value} did not reach preview`);

    await setText(textWithCount('42'));
    await new Promise(resolve => setTimeout(resolve, 700));
    check(await buttonText() === '0', 'Typing without saving must not reload');
    check(await document.save(), 'Save source');
    await waitForCount('42');

    await setText(textWithCount('43')); await document.save();
    await waitFor(() => ['compiling', 'starting'].includes(api.status().status), 'Saved edit must begin updating');
    await setText(textWithCount('44')); await document.save();
    await waitForCount('44'); // A save during an update must not be dropped.

    await setText('#error Saved error reached Roslyn\n' + original); await document.save();
    await waitFor(() => api.status().status === 'compile-error', 'Saved compiler error must be reported');
    check(vscode.languages.getDiagnostics(document.uri).some(d => d.code === 'CS1029'), 'Problems must contain saved Roslyn diagnostics');
    check(await buttonText() === '44', 'Compiler errors must preserve the previous interactive app');
    await setText(textWithCount('45')); await document.save();
    await waitForCount('45');

    // Manual Run still supports unsaved edits.
    await setText('#error Unsaved changes reached Roslyn\n' + original);
    const broken = await api.run();
    check(broken.status === 'compile-error', JSON.stringify(broken));
    await vscode.commands.executeCommand('xui.preview.stop');
    await setText(textWithCount('46')); await document.save();
    await new Promise(resolve => setTimeout(resolve, 900));
    check(api.status().status === 'idle', 'Saving after Stop must not restart the preview');
    console.log('PASS: web extension: sidebar launch, save-only reload, queued saves, last good preview, recovery, Stop, unsaved manual Run, diagnostics');
};
