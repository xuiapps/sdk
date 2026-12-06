// The SDK supplies the static WASM loader; this host has no Blazor components or
// navigation service. Its entry points are PlayerBridge's JS exports. In a VS Code
// srcdoc sandbox the document URL is intentionally different from its asset base.
await Task.CompletedTask;
