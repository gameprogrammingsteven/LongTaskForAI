const $ = id => document.getElementById(id);
const columns = [['todo', 'To do'], ['in-progress', 'In progress'], ['done', 'Done'], ['blocked', 'Blocked']];
const verificationLabels = { none: 'None', basic: 'Basic functionality if possible', tests: 'Write tests/TDD' };
let board = { objectives: [], tickets: [] };
let documents = [];
let externalLinks = [];
let selectedDocument = null;
let savedContent = '';
const splitLinks = text => text.split(/\r?\n/).map(x => x.trim()).filter(Boolean);
function addWebReferences(form) {
  const label = element('label', 'Web references (one HTTP or HTTPS URL per line)');
  const input = element('textarea'); input.name = 'webLinks'; input.rows = 3; label.append(input);
  form.insertBefore(label, form.querySelector('.form-actions'));
}
addWebReferences($('objective-form')); addWebReferences($('ticket-form'));
$('ticket-form').elements.status.append(option('blocked', 'Blocked'));
const subagentLabel = element('label', 'Subagent');
const subagentSelect = element('select'); subagentSelect.name = 'subagent'; subagentLabel.append(subagentSelect);
$('ticket-form').insertBefore(subagentLabel, $('ticket-form').querySelector('.form-actions'));
const sidebar = element('aside'); $('board').before(sidebar);
sidebar.addEventListener('dragover', event => { event.preventDefault(); sidebar.classList.add('drop-target'); });
sidebar.addEventListener('dragleave', () => sidebar.classList.remove('drop-target'));
sidebar.addEventListener('drop', async event => {
  event.preventDefault(); sidebar.classList.remove('drop-target');
  try {
    const files = [...(event.dataTransfer?.files || [])];
    const uri = event.dataTransfer?.getData('text/uri-list') || event.dataTransfer?.getData('text/plain');
    if (files.length) {
      for (const file of files) await api('/api/external-links', { method: 'POST', body: JSON.stringify({ scope: 'app', path: file.path, isDirectory: file.type === '' }) });
    } else if (uri && /^https?:\/\//i.test(uri.trim())) {
      await api('/api/external-links', { method: 'POST', body: JSON.stringify({ scope: 'app', path: uri.trim(), isDirectory: false }) });
    } else throw new Error('Drop a file, folder, or HTTP/HTTPS URL.');
    await refresh();
  } catch (error) { showError(error); }
});
const subagentDialog = element('dialog'); subagentDialog.setAttribute('aria-labelledby', 'subagent-dialog-title');
const subagentForm = element('form');
const subagentTitle = element('h2', 'Project subagents'); subagentTitle.id = 'subagent-dialog-title';
const namesLabel = element('label', 'Subagent names, one per line');
const namesInput = element('textarea'); namesInput.rows = 8; namesLabel.append(namesInput);
const subagentActions = element('div', undefined, 'form-actions');
const cancelSubagents = button('Cancel', () => subagentDialog.close()); cancelSubagents.className = 'secondary';
const saveSubagents = element('button', 'Save subagents'); saveSubagents.type = 'submit';
subagentActions.append(cancelSubagents, saveSubagents);
subagentForm.append(subagentTitle, element('p', 'Clear or change ticket selections before removing or renaming a name.', 'hint'), namesLabel, subagentActions);
subagentDialog.append(subagentForm); document.body.append(subagentDialog);
subagentForm.addEventListener('submit', async event => {
  event.preventDefault();
  try { await api('/api/subagents', { method: 'PUT', body: JSON.stringify(splitLinks(namesInput.value)) }); await refresh(); subagentDialog.close(); }
  catch (error) { showError(error); }
});
const templateActions = element('div', undefined, 'actions'); sidebar.before(templateActions);
for (const name of ['app', 'game']) templateActions.append(button(`Use ${name} template`, async () => {
  if (!confirm(`Apply the ${name} template to an empty board?`)) return;
  await api(`/api/templates/${name}`, { method: 'POST' }); await refresh();
}));

async function api(url, options = {}) {
  const response = await fetch(url, { ...options, headers: { ...(options.body ? { 'Content-Type': 'application/json' } : {}), ...options.headers } });
  if (!response.ok) {
    const text = await response.text();
    let message = text;
    try { message = JSON.parse(text).error || text; } catch { /* Non-JSON server errors are shown as received. */ }
    throw new Error(message || `Request failed (${response.status})`);
  }
  return response.status === 204 ? null : response.json();
}
function showError(error) {
  const message = error instanceof Error ? error.message : String(error);
  $('error').textContent = message;
  $('error').hidden = false;
  if (document.querySelector('dialog[open]')) alert(message);
}
function element(tag, text, className) {
  const node = document.createElement(tag);
  if (text !== undefined) node.textContent = text;
  if (className) node.className = className;
  return node;
}
function option(value, text) { const node = element('option', text); node.value = value; return node; }
function button(text, action) { const node = element('button', text); node.type = 'button'; node.addEventListener('click', () => Promise.resolve().then(action).catch(showError)); return node; }
function fillObjectives(select, includeAll = false) {
  const selected = select.value;
  select.replaceChildren();
  if (includeAll) select.append(option('', 'All objectives'));
  for (const objective of board.objectives) select.append(option(objective.id, objective.title));
  if ([...select.options].some(item => item.value === selected)) select.value = selected;
}
async function refresh() {
  [board, documents, externalLinks] = await Promise.all([api('/api/board'), api('/api/documents'), api('/api/external-links')]);
  fillObjectives($('objective-filter'), true);
  renderBoard();
}
function renderBoard() {
  const filter = $('objective-filter').value;
  $('edit-objective').disabled = !filter;
  sidebar.replaceChildren(element('h3', 'Project context'));
  const listContext = (scope, urls) => [...documents.filter(x => x.path.startsWith(scope + '/')).map(x => x.path), ...externalLinks.filter(x => x.scope === scope).map(x => x.fullPath), ...urls].join('\n') || 'No context yet.';
  const contextArea = (heading, value) => { const label = element('label', heading); const area = element('textarea'); area.readOnly = true; area.rows = 4; area.value = value; label.append(area); sidebar.append(label); };
  contextArea('Global documents and web links', listContext('app', board.projectWebLinks));
  const selected = board.objectives.find(x => x.id === filter);
  contextArea('Selected objective context', selected ? listContext(`objectives/${selected.id}`, selected.webLinks) : 'Select an objective.');
  sidebar.append(button('Edit project links', async () => { const value = prompt('HTTP or HTTPS URLs, one per line:', board.projectWebLinks.join('\n')); if (value !== null) { await api('/api/project-links', { method: 'PUT', body: JSON.stringify(splitLinks(value)) }); await refresh(); } }));
  sidebar.append(element('h3', 'Objective priority'), element('p', board.priorityGuidance, 'hint'));
  board.objectives.forEach((objective, index) => {
    const row = element('div', undefined, 'actions');
    row.append(button(objective.title, () => { $('objective-filter').value = objective.id; renderBoard(); }));
    for (const [label, delta] of [['Up', -1], ['Down', 1]]) { const b = button(label, async () => { const ids = board.objectives.map(x => x.id); const target = index + delta; if (target < 0 || target >= ids.length) return; [ids[index], ids[target]] = [ids[target], ids[index]]; await api('/api/objectives/order', { method: 'PUT', body: JSON.stringify(ids) }); await refresh(); }); b.disabled = index + delta < 0 || index + delta >= board.objectives.length; row.append(b); }
    sidebar.append(row);
  });
  sidebar.append(element('h3', 'Subagents'));
  contextArea('Project subagents', board.subagents.join('\n') || 'No subagents configured.');
  sidebar.append(button('Manage subagents', () => {
    namesInput.value = board.subagents.join('\n');
    subagentDialog.showModal();
  }));
  const root = $('board');
  root.style.gridTemplateColumns = 'repeat(4, minmax(240px, 1fr))';
  root.replaceChildren();
  for (const [status, label] of columns) {
    const tickets = board.tickets.filter(ticket => ticket.status === status && (!filter || ticket.objectiveId === filter));
    const column = element('section', undefined, 'column');
    const header = element('div', undefined, 'column-head');
    header.append(element('h3', label), element('span', String(tickets.length), 'count'));
    column.append(header);
    if (!tickets.length) column.append(element('p', 'No tickets here yet.', 'empty'));
    for (const ticket of tickets) {
      const card = element('article', undefined, 'card');
      const objective = board.objectives.find(item => item.id === ticket.objectiveId);
      card.append(element('span', objective?.title || 'Unknown objective', 'badge'), element('h4', ticket.title));
      if (ticket.description) card.append(element('p', ticket.description));
      card.append(element('p', `Post-task verify: ${verificationLabels[ticket.verification] || ticket.verification}`));
      card.append(element('p', `Subagent: ${ticket.subagent || 'None'}`));
      const actions = element('div', undefined, 'card-actions');
      const move = element('select');
      move.setAttribute('aria-label', `Change status for ${ticket.title}`);
      for (const [value, name] of columns) move.append(option(value, name));
      move.value = ticket.status;
      move.addEventListener('change', async () => {
        try { await api(`/api/tickets/${ticket.id}/status`, { method: 'PUT', body: JSON.stringify({ status: move.value }) }); await refresh(); }
        catch (error) { move.value = ticket.status; showError(error); }
      });
      actions.append(move, button('Edit', () => openTicket(ticket)), button('Context', () => openContext(ticket.id)), button('Delete', async () => {
        if (confirm(`Delete ticket "${ticket.title}"?`)) { await api(`/api/tickets/${ticket.id}`, { method: 'DELETE' }); await refresh(); }
      }));
      card.append(actions);
      column.append(card);
    }
    root.append(column);
  }
}
function openObjective(objective = null) {
  const form = $('objective-form');
  form.reset();
  form.elements.id.value = objective?.id || '';
  form.elements.title.value = objective?.title || '';
  form.elements.description.value = objective?.description || '';
  form.elements.webLinks.value = (objective?.webLinks || []).join('\n');
  $('objective-dialog').showModal();
}
$('objective-button').addEventListener('click', () => openObjective());
$('edit-objective').addEventListener('click', () => openObjective(board.objectives.find(x => x.id === $('objective-filter').value)));
$('objective-filter').addEventListener('change', renderBoard);
$('objective-form').addEventListener('submit', async event => {
  event.preventDefault();
  const form = event.currentTarget;
  const id = form.elements.id.value;
  try {
    const saved = await api(id ? `/api/objectives/${id}` : '/api/objectives', { method: id ? 'PUT' : 'POST', body: JSON.stringify({ title: form.elements.title.value, description: form.elements.description.value, webLinks: splitLinks(form.elements.webLinks.value) }) });
    await refresh(); $('objective-filter').value = saved.id; renderBoard(); $('objective-dialog').close();
  } catch (error) { showError(error); }
});
function openTicket(ticket = null) {
  if (!board.objectives.length) { alert('Create a current objective before adding a ticket.'); openObjective(); return; }
  const form = $('ticket-form');
  form.reset(); fillObjectives(form.elements.objectiveId);
  form.elements.id.value = ticket?.id || '';
  form.elements.title.value = ticket?.title || '';
  form.elements.description.value = ticket?.description || '';
  form.elements.objectiveId.value = ticket?.objectiveId || $('objective-filter').value || board.objectives[0].id;
  form.elements.status.value = ticket?.status || 'todo';
  form.elements.verification.value = ticket?.verification || 'none';
  subagentSelect.replaceChildren(option('', 'None'), ...board.subagents.map(name => option(name, name)));
  subagentSelect.value = ticket?.subagent || '';
  form.elements.webLinks.value = (ticket?.webLinks || []).join('\n');
  const list = $('ticket-documents'); list.replaceChildren();
  if (!documents.length && !externalLinks.length) list.append(element('p', 'No documents yet.', 'hint'));
  for (const doc of documents) {
    const label = element('label'); const input = element('input'); input.type = 'checkbox'; input.value = doc.path;
    input.checked = ticket?.linkedDocuments.includes(doc.path) || false;
    label.append(input, document.createTextNode(`${doc.scope} / ${doc.path.split('/').pop()}`)); list.append(label);
  }
  for (const link of externalLinks) {
    const label = element('label'); const input = element('input'); input.type = 'checkbox'; input.value = link.reference;
    input.checked = ticket?.linkedDocuments.includes(link.reference) || false;
    label.append(input, document.createTextNode(`${link.scope} / external ${link.isDirectory ? 'folder' : 'file'}: ${link.fullPath}`)); list.append(label);
  }
  $('ticket-dialog').showModal();
}
$('ticket-button').addEventListener('click', () => openTicket());
$('ticket-form').addEventListener('submit', async event => {
  event.preventDefault();
  const form = event.currentTarget, id = form.elements.id.value;
  const payload = { title: form.elements.title.value, description: form.elements.description.value, objectiveId: form.elements.objectiveId.value, status: form.elements.status.value, verification: form.elements.verification.value, linkedDocuments: [...$('ticket-documents').querySelectorAll('input:checked')].map(input => input.value), webLinks: splitLinks(form.elements.webLinks.value), subagent: subagentSelect.value };
  try { await api(id ? `/api/tickets/${id}` : '/api/tickets', { method: id ? 'PUT' : 'POST', body: JSON.stringify(payload) }); await refresh(); $('ticket-dialog').close(); }
  catch (error) { showError(error); }
});
async function openContext(id) {
  const context = await api(`/api/tickets/${id}/context`);
  $('context-output').textContent = JSON.stringify(context, null, 2);
  $('context-dialog').showModal();
}
$('copy-context').addEventListener('click', async () => { try { await navigator.clipboard.writeText($('context-output').textContent); $('copy-context').textContent = 'Copied'; setTimeout(() => $('copy-context').textContent = 'Copy JSON', 2000); } catch (error) { showError(error); } });
function hasUnsavedDocument() { return selectedDocument && $('document-form').elements.content.value !== savedContent; }
function allowDiscard() { return !hasUnsavedDocument() || confirm('Discard unsaved document changes?'); }
async function selectDocument(path) {
  if (!allowDiscard()) return;
  const doc = await api(`/api/documents/content?path=${encodeURIComponent(path)}`);
  selectedDocument = path; savedContent = doc.content;
  $('document-name').textContent = path;
  $('document-form').elements.content.value = doc.content;
  $('document-form').elements.content.disabled = false;
  $('document-form').querySelector('button').disabled = false;
}
function renderDocuments() {
  const list = $('document-list'); list.replaceChildren();
  if (!documents.length) list.append(element('p', 'No documents yet.', 'hint'));
  for (const doc of documents) { const item = button(`${doc.scope} / ${doc.path.split('/').pop()}`, () => selectDocument(doc.path)); item.className = 'secondary'; list.append(item); }
  const scope = $('new-document-form').elements.scope; scope.replaceChildren(option('app', 'Overall app'));
  for (const objective of board.objectives) scope.append(option(`objectives/${objective.id}`, objective.title));
}
$('documents-button').addEventListener('click', () => { renderDocuments(); $('documents-dialog').showModal(); });
$('new-document-form').addEventListener('submit', async event => {
  event.preventDefault(); if (!allowDiscard()) return;
  const form = event.currentTarget; const path = `${form.elements.scope.value}/${form.elements.filename.value}`;
  try {
    await api('/api/documents/content', { method: 'POST', body: JSON.stringify({ path, content: '' }) });
    documents = await api('/api/documents'); renderDocuments(); selectedDocument = null; await selectDocument(path); form.elements.filename.value = '';
  } catch (error) { showError(error); }
});
$('document-form').addEventListener('submit', async event => {
  event.preventDefault();
  try { const result = await api('/api/documents/content', { method: 'PUT', body: JSON.stringify({ path: selectedDocument, content: event.currentTarget.elements.content.value }) }); savedContent = result.content; }
  catch (error) { showError(error); }
});
document.querySelectorAll('[data-close]').forEach(node => node.addEventListener('click', () => { const dialog = node.closest('dialog'); if (dialog.id !== 'documents-dialog' || allowDiscard()) dialog.close(); }));
$('documents-dialog').addEventListener('cancel', event => { if (!allowDiscard()) event.preventDefault(); });
$('documents-dialog').addEventListener('close', () => { $('document-form').elements.content.value = savedContent; });
refresh().catch(showError);
