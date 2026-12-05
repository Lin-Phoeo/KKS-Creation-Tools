function closeEditorDocument(p) {
  const bridge = window.ZzzUiEditorBridge;
  if (!bridge || window.__zzzMcpDocumentId !== p.documentId || location.href !== p.url)
    return { ok: false, error: 'Document changed; attach again.' };
  const state = bridge.getState();
  if (state.revision !== p.revision)
    return { ok: false, error: 'Revision changed before closing; read and export again.' };
  if (state.previewingDraft)
    return { ok: false, error: 'Apply or cancel the active draft before closing.' };
  const stable = value => Array.isArray(value) ? value.map(stable)
    : value && typeof value === 'object'
      ? Object.fromEntries(Object.keys(value).sort().map(key => [key, stable(value[key])])) : value;
  if (state.unsaved && (!p.savedConfig || JSON.stringify(stable(state.config)) !== JSON.stringify(stable(p.savedConfig))))
    return { ok: false, error: 'Export the current configuration before closing.' };
  // No asynchronous gap between checking this document and asking it to close itself.
  window.close();
  return { ok: true, closeRequested: true };
}
