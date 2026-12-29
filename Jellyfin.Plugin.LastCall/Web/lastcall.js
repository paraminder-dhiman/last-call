/* Last Call · the part of the plugin that runs in the browser.
   This is the file that ships. The server part adds it to Jellyfin's page and answers everything under /LastCall.

   How it stays at home in any theme
   · It writes the same HTML and the same class names as Jellyfin's own cards, rows, buttons, lists and dialogs, so a theme styles it without knowing it.
   · Its rows are Jellyfin's own row elements. Scrolling, arrows, lazy pictures, menus and refresh are Jellyfin's.
   · lastcall.css only adds what Jellyfin has no part for, and takes its colours from Jellyfin's variables.
   The browser only ever talks to Jellyfin. The address of Maintainerr never leaves the server. */
(() => {
  'use strict';
  if (window.LastCall) return;

  // ---------- words. One table, so another language is one more table ----------
  const T = {
    name: 'Last Call', leaving: 'Leaving soon', votes: 'Up for a vote', yours: 'Your call',
    left: d => d <= 0 ? 'Last day' : d === 1 ? '1 day left' : `${d} days left`,
    leaves: date => `Leaves ${date}`,
    leavesIn: (d, date) => d <= 0 ? 'This is the last day to watch it.' : `Leaves in ${d === 1 ? '1 day' : d + ' days'}, on ${date}.`,
    leavesSoon: 'On the list to leave. No date yet.',
    tally: (remove, keep) => `${remove} remove · ${keep} keep`,
    question: 'Should this go?', remove: 'Remove', keep: 'Keep',
    favorite: 'Someone has this as a favorite, so it stays.',
    ask: 'Ask to remove', askTitle: name => `Ask to remove ${name}?`,
    askText: 'Everyone can then vote remove or keep. The admin has the last word.',
    asked: 'Asked. Everyone can vote on it now.',
    play: 'Play', more: 'More', approve: 'Approve', decline: 'Decline', cancel: 'Cancel', close: 'Close',
    approved: (name, d) => d ? `${name} leaves in ${d} days.` : `${name} is on the Leaving soon list.`,
    declined: name => `${name} stays.`,
    onHome: 'Open votes on my home page', nowHome: 'Open votes are on your home page.', nowIcon: 'Open votes are behind the icon at the top now.',
    noVotes: 'No open votes. Open a title you have watched to ask for its removal.',
    noLeaving: 'Nothing is leaving.',
    undo: 'Undo', undone: name => `${name} is off the list and stays.`,
    notTaken: 'Maintainerr didn’t take it, so nothing has changed. Try again in a moment.', noList: 'Maintainerr has no Leaving soon list for this library, so the vote stays open.',
    failed: 'That didn’t work. Try again in a moment.'
  };

  // ---------- small helpers ----------
  const root = document.documentElement;
  const esc = s => String(s ?? '').replace(/[&<>"']/g, c => `&#${c.charCodeAt(0)};`);
  const tv = () => root.classList.contains('layout-tv');          // the TV layout has its own way of moving focus. Not covered yet
  const calm = () => matchMedia('(prefers-reduced-motion: reduce)').matches;
  const day = iso => new Date(iso).toLocaleDateString(undefined, { day: 'numeric', month: 'short' });
  const icon = (name, more = '') => `<span class="material-icons ${name} ${more}" aria-hidden="true"></span>`;
  const linkTo = t => `#/details?id=${encodeURIComponent(t.Id)}&serverId=${encodeURIComponent(ApiClient.serverId())}`;
  const picture = (t, height) => t.ImageTag ? ApiClient.getUrl(`Items/${t.ImageId || t.Id}/Images/Primary`, { fillHeight: height, quality: 96, tag: t.ImageTag }) : '';
  const hasDays = t => typeof t.Days === 'number';                // a list without a date yet, for example while Maintainerr is set to do nothing

  // ---------- the server ----------
  const read = path => ApiClient.getJSON(ApiClient.getUrl('LastCall/' + path));
  const write = (type, path, body = {}) => ApiClient.ajax({ type, url: ApiClient.getUrl('LastCall/' + path), data: JSON.stringify(body), contentType: 'application/json', dataType: 'json' });

  let state = null, asking = null;
  // Several parts of a page ask at the same moment. They share one request.
  function load() {
    asking ??= read('State').then(s => (state = s)).finally(() => { asking = null; });
    return asking;
  }

  // ---------- cards: Jellyfin's own markup, as cardBuilder.js writes it ----------
  const mark = t => {
    if (!hasDays(t)) return '';
    const n = t.Days <= 0 ? ['Last', 'day'] : [t.Days, t.Days === 1 ? 'day' : 'days'];
    return `<div class="lastcall-mark${t.Days <= 3 ? ' lastcall-close' : ''}" aria-hidden="true"><b>${n[0]}</b><span>${n[1]}</span></div>`;
  };

  const over = (cls, action, word, name) => `<button is="paper-icon-button-light" class="cardOverlayButton cardOverlayButton-hover itemAction paper-icon-button-light ${cls}" data-action="${action}" title="${word}">${icon(name, 'cardOverlayButtonIcon cardOverlayButtonIcon-hover')}</button>`;
  const HOVER = `<div class="cardOverlayContainer itemAction" data-action="link">${over('cardOverlayFab-primary', 'resume', T.play, 'play_arrow')}<div class="cardOverlayButton-br flex">${over('', 'menu', T.more, 'more_vert')}</div></div>`;

  function card(t, i, second, onPicture = '', say = second) {
    const name = esc(t.Name), url = linkTo(t), img = picture(t, 480);
    const image = img ? `class="cardImageContainer coveredImage cardContent itemAction lazy" data-src="${esc(img)}"`
      : `class="cardImageContainer coveredImage defaultCardBackground defaultCardBackground${i % 5 + 1} cardContent itemAction"`;
    const same = `data-id="${esc(t.Id)}" data-serverid="${esc(ApiClient.serverId())}" data-type="${esc(t.Type)}" data-isfolder="${t.Type === 'Series'}"`;
    const hover = root.classList.contains('layout-desktop') ? HOVER : '';
    return `<div data-index="${i}" ${same} class="card overflowPortraitCard card-hoverable card-withuserdata">
      <div class="cardBox cardBox-bottompadded"><div class="cardScalable">
        <div class="cardPadder cardPadder-overflowPortrait">${img ? icon(t.Type === 'Series' ? 'tv' : 'movie', 'cardImageIcon') : ''}</div>
        <a href="${url}" data-action="link" ${image} aria-label="${name}${say ? ', ' + esc(say) : ''}" role="img">${img ? '' : icon(t.Type === 'Series' ? 'tv' : 'movie', 'cardImageIcon')}</a>
        ${hover}${onPicture}
      </div><div class="cardFooter cardFooter-transparent">
        <div class="cardText cardTextCentered cardText-first"><bdi><a href="${url}" ${same} class="itemAction textActionButton" title="${name}" data-action="link">${name}</a></bdi></div>
        <div class="cardText cardTextCentered cardText-secondary"><bdi>${second ? esc(second) : '&nbsp;'}</bdi></div>
      </div></div></div>`;
  }
  const leavingCard = (t, i) => hasDays(t) ? card(t, i, T.leaves(day(t.Date)), mark(t), T.left(t.Days)) : card(t, i, t.Year);

  // ---------- home: the rows ----------
  const unanswered = s => s.Votes.filter(v => !v.Mine && !v.Favorite);   // what still waits for this user's vote
  function row(cls, title, items, html) {
    const box = document.createElement('div');
    box.className = `verticalSection hide lastcall-row ${cls}`;      // hidden until it has something to show, and Jellyfin hides it again when it runs empty
    box.innerHTML = `<div class="sectionTitleContainer sectionTitleContainer-cards padded-left">
        <a is="emby-linkbutton" href="#" class="more button-flat button-flat-mini sectionTitleTextButton lastcall-open"><h2 class="sectionTitle sectionTitle-cards">${title}</h2>${icon('chevron_right')}</a>
      </div>
      <div is="emby-scroller" class="padded-top-focusscale padded-bottom-focusscale" data-centerfocus="true"><div is="emby-itemscontainer" class="itemsContainer scrollSlider focuscontainer-x"></div></div>`;
    box.querySelector('.lastcall-open').addEventListener('click', e => { e.preventDefault(); openWindow(); });
    const list = box.querySelector('.itemsContainer');
    list.fetchData = () => load().then(items);
    list.getItemsHtml = found => found.map(html).join('');
    list.parentContainer = box;
    return box;
  }
  function addRows(sections) {
    if (!sections.firstElementChild || sections.querySelector('.lastcall-row')) return;
    // After what you are in the middle of, before what is new. Jellyfin takes the class verticalSection off the one that holds "Latest"
    const latest = [...sections.children].find(s => !s.classList.contains('verticalSection')) || null;
    const rows = [
      row('lastcall-leaving', T.leaving, s => s.Leaving, leavingCard),
      row('lastcall-votes', T.votes, s => s.Row ? unanswered(s) : [], (v, i) => card(v, i, T.tally(v.Remove, v.Keep)))
    ];
    for (const r of rows) sections.insertBefore(r, latest);
    for (const r of rows) r.querySelector('.itemsContainer').resume?.({ refresh: true })?.catch(() => {});
  }
  const watched = new WeakSet();
  function showHome(page) {
    const sections = page.querySelector('#homeTab .sections');
    if (!sections) return;
    if (!watched.has(sections)) { watched.add(sections); new MutationObserver(() => addRows(sections)).observe(sections, { childList: true }); }   // Jellyfin empties this box and fills it again
    addRows(sections);
  }

  // ---------- the page of one title ----------
  const pageId = () => new URLSearchParams(location.hash.split('?')[1] || '').get('id');
  const votes = (v, id, name) => `<span class="lastcall-buttons" data-id="${esc(id)}" data-name="${esc(name)}">${[['remove', T.remove], ['keep', T.keep]].map(([k, word]) =>
    `<button is="emby-button" type="button" class="raised emby-button lastcall-vote" data-vote="${k}" aria-pressed="${v.Mine === k}">${icon('check')}<span>${word}</span></button>`).join('')}</span>`;
  const bar = v => { const all = v.Remove + v.Keep; return `<div class="itemProgressBar lastcall-tally" aria-hidden="true"><div class="itemProgressBarForeground" style="width:${all ? Math.round(v.Remove / all * 100) : 0}%"></div></div>`; };

  async function showItem(page) {
    const id = pageId(); if (!id) return;
    const item = await read('Items/' + encodeURIComponent(id)).catch(() => null);
    if (pageId() !== id) return;                                     // you were quicker than the server
    const name = item?.Name || '';

    // the note, first thing in the text of the page. It sits in Jellyfin's own text block, so it is left or centred like the rest of it
    const text = page.querySelector('.detailSectionContent'); let note = page.querySelector('.lastcall-note'), html = '';
    if (item?.Leaving) html = `${icon('schedule')}<span>${typeof item.Leaving.Days === 'number' ? T.leavesIn(item.Leaving.Days, day(item.Leaving.Date)) : T.leavesSoon}</span>`;
    else if (item?.Vote?.Favorite) html = `${icon('favorite')}<span>${T.favorite}</span>`;
    else if (item?.Vote) html = `<span class="lastcall-ask-line"><strong>${T.question}</strong> <span class="secondaryText">${T.tally(item.Vote.Remove, item.Vote.Keep)}</span></span>${votes(item.Vote, id, name)}`;
    if (!html) note?.remove();
    else if (text) { if (!note) { note = document.createElement('div'); note.className = 'lastcall-note'; text.prepend(note); } if (note.dataset.now !== html) { note.dataset.now = html; note.innerHTML = `<div class="lastcall-note-in">${html}</div>`; } }

    // the icon, in the row of icons Jellyfin already has
    const buttons = page.querySelector('.mainDetailButtons'); let ask = page.querySelector('.lastcall-ask');
    if (!item?.CanAsk) ask?.remove();
    else if (buttons) {
      if (!ask) {
        const hold = document.createElement('div');
        hold.innerHTML = '<button is="emby-button" type="button" class="button-flat emby-button detailButton lastcall-ask"><div class="detailButton-content">' + icon('event_busy', 'detailButton-icon') + '</div></button>';
        ask = hold.firstElementChild; ask.title = T.ask; ask.setAttribute('aria-label', T.ask); buttons.insertBefore(ask, buttons.querySelector('.btnMoreCommands'));
      }
      ask.onclick = () => openAsk(id, name, item.Favorite);
    }
    if (!page.lastcallListens) {                                     // marking it watched, or a favorite, changes what you may ask
      page.lastcallListens = true;
      page.addEventListener('click', e => { if (e.target.closest('.btnPlaystate, .btnUserRating')) setTimeout(() => showItem(page), 700); });
    }
  }
  const nowPage = () => document.querySelector('#itemDetailPage:not(.hide)');

  // ---------- dialogs: Jellyfin's own, large for the list, small for a question ----------
  let shut = null;
  function openDialog(html, cls, onClick) {
    shut?.();
    const before = document.activeElement, back = document.createElement('div'), box = document.createElement('div'), large = cls.includes('dialog-fixedSize');
    back.className = 'dialogBackdrop'; box.className = 'dialogContainer';
    box.innerHTML = `<div class="focuscontainer dialog smoothScrollY formDialog opened ${cls}" role="dialog" aria-modal="true" aria-label="${T.name}">${html}</div>`;
    document.body.append(back, box); void back.offsetWidth; back.classList.add('dialogBackdropOpened');
    const dlg = box.firstElementChild, stop = new AbortController();
    if (!calm()) dlg.style.animation = `${large ? 'slideup' : 'scaleup'} 180ms ease-out both`;
    document.body.classList.add('noScroll');
    const close = () => {
      if (shut !== close) return; shut = null; stop.abort();
      document.body.classList.remove('noScroll'); back.classList.remove('dialogBackdropOpened'); box.style.pointerEvents = 'none';
      if (!calm()) dlg.style.animation = `${large ? 'slidedown' : 'fadeout'} 140ms ease-out both`;
      setTimeout(() => { box.remove(); back.remove(); }, calm() ? 0 : 200);
      if (before?.isConnected) before.focus({ preventScroll: true });
    };
    shut = close;
    const listen = (on, what, fn) => on.addEventListener(what, fn, { signal: stop.signal });
    listen(box, 'click', e => { if (e.target === box || e.target.closest('.lastcall-shut')) return close(); if (e.target.closest('a[href^="#/"]')) return close(); onClick?.(e); });
    listen(document, 'keydown', e => {
      if (e.key === 'Escape') { e.preventDefault(); e.stopPropagation(); return close(); }
      if (e.key !== 'Tab') return;
      const all = [...dlg.querySelectorAll('a[href], button:not(:disabled)')], first = all[0], last = all[all.length - 1];
      if (e.shiftKey ? document.activeElement === first : document.activeElement === last) { e.preventDefault(); (e.shiftKey ? last : first)?.focus(); }
    });
    listen(window, 'hashchange', close);
    dlg.querySelector('[autofocus]')?.focus({ preventScroll: true });
    return dlg;
  }
  const small = (title, text, buttons) => `<div class="formDialogHeader formDialogHeader-clear justify-content-center"><h1 class="formDialogHeaderTitle lastcall-title">${title}</h1></div>
    <div class="formDialogContent no-grow"><div class="dialogContentInner dialog-content-centered lastcall-text">${text}</div></div>
    <div class="formDialogFooter formDialogFooter-clear formDialogFooter-flex">${buttons}</div>`;
  const button = (cls, word, more = '') => `<button is="emby-button" type="button" class="raised emby-button formDialogFooterItem formDialogFooterItem-autosize ${cls}" ${more}>${word}</button>`;
  const SMALL = 'align-items-center justify-content-center lastcall-small';

  function openAsk(id, name, favorite) {
    if (favorite) return openDialog(small(esc(name), T.favorite, button('lastcall-shut', T.close, 'autofocus')), SMALL);
    openDialog(small(esc(T.askTitle(name)), T.askText, button('button-submit lastcall-do', T.ask, 'autofocus') + button('lastcall-shut', T.cancel)), SMALL, e => {
      const b = e.target.closest('.lastcall-do'); if (!b) return;
      change(b, () => write('POST', `Votes/${id}`, { Vote: 'remove' })).then(ok => { if (ok) { shut?.(); toast(T.asked); } });
    });
  }

  // ---------- the window: open votes, what is leaving, and the admin's own list ----------
  function listRow(t, middle, end) {
    const img = picture(t, 200), name = esc(t.Name);
    return `<div class="listItem listItem-border lastcall-item" data-id="${esc(t.Id)}" data-name="${name}">
      <a class="lastcall-poster${img ? '' : ' defaultCardBackground defaultCardBackground3'}" href="${linkTo(t)}" tabindex="-1" aria-hidden="true"${img ? ` style="background-image:url('${esc(img)}')"` : ''}>${img ? '' : icon(t.Type === 'Series' ? 'tv' : 'movie')}</a>
      <div class="listItemBody"><a class="listItemBodyText lastcall-name" href="${linkTo(t)}">${name}</a><div class="listItemBodyText secondary">${middle}</div></div>
      <div class="lastcall-end">${end}</div></div>`;
  }
  function windowHtml() {
    const { Admin: admin, Votes: open, Leaving: leaving } = state, block = (title, rows, none, more = '') => `<div class="verticalSection lastcall-block"><div class="lastcall-head"><h2 class="sectionTitle">${title}</h2>${more}</div>${rows.length ? `<div class="paperList">${rows.join('')}</div>` : `<p class="secondaryText">${none}</p>`}</div>`;
    // each user's own choice, with Jellyfin's own checkbox, so it looks like every other setting in the theme
    const choice = `<label class="lastcall-choice"><input type="checkbox" is="emby-checkbox" class="lastcall-home"${state.Row ? ' checked' : ''}><span>${T.onHome}</span></label>`;
    const decide = name => `<span class="lastcall-buttons"><button is="emby-button" type="button" class="raised emby-button lastcall-decide" data-do="Approve" aria-label="${T.approve} · ${esc(name)}">${T.approve}</button><button is="emby-button" type="button" class="button-flat emby-button lastcall-decide" data-do="Decline" aria-label="${T.decline} · ${esc(name)}">${T.decline}</button></span>`;
    const undo = name => `<span class="lastcall-buttons"><button is="emby-button" type="button" class="button-flat emby-button lastcall-undo" aria-label="${T.undo} · ${esc(name)}">${T.undo}</button></span>`;   // only the admin, and only on what a vote put there
    const sorted = admin ? [...open].sort((a, b) => a.Favorite - b.Favorite || (b.Remove - b.Keep) - (a.Remove - a.Keep)) : open;
    return block(admin ? T.yours : T.votes, sorted.map(v => listRow(v, (v.Favorite ? T.favorite : T.tally(v.Remove, v.Keep)) + (v.Favorite ? '' : bar(v)), v.Favorite ? '' : admin ? decide(v.Name) : votes(v, v.Id, v.Name))), T.noVotes, choice)
      + block(T.leaving, leaving.map(t => listRow(t, hasDays(t) ? T.leaves(day(t.Date)) : esc(t.Year), (hasDays(t) ? `<span class="lastcall-left">${T.left(t.Days)}</span>` : '') + (t.Undo ? undo(t.Name) : ''))), T.noLeaving);
  }
  async function openWindow() {
    try { await load(); } catch { return toast(T.failed); }
    const dlg = openDialog(`<div class="formDialogHeader formDialogHeader-clear"><button is="paper-icon-button-light" type="button" class="paper-icon-button-light lastcall-shut" autofocus title="${T.close}" aria-label="${T.close}">${icon('arrow_back')}</button><h3 class="formDialogHeaderTitle">${T.name}</h3></div>
      <div class="formDialogContent smoothScrollY"><div class="dialogContentInner dialog-content-centered lastcall-window">${windowHtml()}</div></div>`, 'dialog-fixedSize dialog-small lastcall-large', async e => {
      const b = e.target.closest('.lastcall-decide, .lastcall-undo'); if (!b) return onVote(e);
      const line = b.closest('.lastcall-item'), { id, name } = line.dataset, back = b.classList.contains('lastcall-undo'), yes = b.dataset.do === 'Approve';
      line.classList.add('lastcall-gone');
      if (!await change(b, () => write('POST', back ? `Leaving/${id}/Undo` : `Votes/${id}/${b.dataset.do}`))) return line.classList.remove('lastcall-gone');
      toast(back ? T.undone(name) : yes ? T.approved(name, state.Leaving.find(t => t.Id === id)?.Days) : T.declined(name));
    });
    dlg.addEventListener('change', async e => {
      const box = e.target.closest('.lastcall-home'); if (!box) return;
      const on = box.checked; box.disabled = true;
      try { await write('POST', 'Me', { Row: on }); await load(); await redraw(); dlg.querySelector('.lastcall-home').focus({ preventScroll: true }); toast(on ? T.nowHome : T.nowIcon); }
      catch { box.disabled = false; box.checked = !on; toast(T.failed); }
    });
  }

  // ---------- one way to change something, and one way to show it everywhere ----------
  async function change(b, send) {
    const all = [...(b.closest('.lastcall-buttons, .formDialogFooter') || b.parentElement).querySelectorAll('button')];
    for (const x of all) x.disabled = true;                          // no double votes on a double tap
    try { await send(); await load(); await redraw(); return true; } catch (e) { toast({ 502: T.notTaken, 422: T.noList }[e?.status] || T.failed); return false; } finally { for (const x of all) x.disabled = false; }
  }
  // Pressing your own vote again takes it back.
  function onVote(e) {
    const b = e.target.closest('.lastcall-vote'); if (!b) return Promise.resolve(false);
    const { id } = b.closest('[data-id]').dataset;
    return change(b, () => b.getAttribute('aria-pressed') === 'true' ? write('DELETE', `Votes/${id}`) : write('POST', `Votes/${id}`, { Vote: b.dataset.vote }));
  }
  async function redraw() {
    const open = document.querySelector('.lastcall-window'); if (open) { const at = open.contains(document.activeElement) && document.activeElement.closest('.lastcall-item')?.dataset.id, what = document.activeElement?.dataset.vote; open.innerHTML = windowHtml(); if (at) [...open.querySelectorAll('.lastcall-item')].find(r => r.dataset.id === at)?.querySelector(what ? `[data-vote="${what}"]` : 'button')?.focus({ preventScroll: true }); }
    door();
    const page = nowPage();
    await Promise.all([page && showItem(page), ...[...document.querySelectorAll('.lastcall-row .itemsContainer')].map(l => l.refreshItems?.())]);
  }

  // ---------- the icon in the top bar ----------
  // For a user it stands in for the home row, so it is there whenever they have switched the row off. For the admin it is also there while something waits for a decision.
  const BALLOT = '<svg viewBox="0 0 24 24"><path fill-rule="evenodd" d="M8.500 1.500h7A1.500 1.500 0 0 1 17 3v10.500H7V3a1.500 1.500 0 0 1 1.500-1.500zM10.300 4.700v5.600L14.800 7.500zM3.800 11H5.300v4.200h13.400V11h1.500l1.800 4.200V20.500a2 2 0 0 1-2 2H4a2 2 0 0 1-2-2v-5.300z"/></svg>';   // a film going into a voting box
  function door() {
    const n = !state ? 0 : state.Admin ? state.Votes.filter(v => !v.Favorite).length : unanswered(state).length;
    let b = document.querySelector('.lastcall-door'); if (!state || tv() || (state.Row && !(state.Admin && n))) return b?.remove();
    const old = document.querySelector('.headerRight .headerUserButton'), box = document.querySelector('.MuiAppBar-root .MuiToolbar-root > .MuiBox-root');   // Legacy layout, Modern layout
    if (!b?.isConnected) {
      if (!old && !box) return;
      const hold = document.createElement('div');
      hold.innerHTML = `<button is="paper-icon-button-light" type="button" class="paper-icon-button-light headerButton headerButtonRight lastcall-door"><span class="material-icons lastcall-icon" aria-hidden="true">${BALLOT}</span><span class="lastcall-count"></span></button>`;
      b = hold.firstElementChild; b.addEventListener('click', openWindow); old ? old.before(b) : box.append(b);
    }
    b.title = state.Admin ? T.yours : T.votes; b.setAttribute('aria-label', n ? `${b.title} · ${n}` : b.title);
    const count = b.querySelector('.lastcall-count'); count.textContent = n; count.hidden = !n;
  }

  // ---------- Jellyfin's small message at the foot of the page ----------
  function toast(text) {
    let box = document.querySelector('.toastContainer'); if (!box) { box = document.createElement('div'); box.className = 'toastContainer'; document.body.append(box); }
    const t = document.createElement('div'); t.className = 'toast'; t.setAttribute('role', 'status'); t.textContent = text; box.append(t);
    setTimeout(() => t.classList.add('toastVisible'), 30); setTimeout(() => t.classList.add('toastHide'), 3600); setTimeout(() => t.remove(), 4000);
  }

  // ---------- start: Jellyfin says which page is on show ----------
  document.addEventListener('viewshow', e => {
    if (tv() || !window.ApiClient?.getCurrentUserId?.()) return;
    if (e.target.id === 'indexPage') showHome(e.target);
    if (e.target.id === 'itemDetailPage') showItem(e.target);
    load().then(door).catch(() => {});                               // no answer from the server part: everything stays as plain Jellyfin
  });
  document.addEventListener('click', e => { if (e.target.closest('.lastcall-note')) onVote(e); });
  window.LastCall = { open: openWindow, refresh: () => load().then(redraw) };
})();
