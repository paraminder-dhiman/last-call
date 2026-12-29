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
    question: 'Should this go?', questionShow: 'Should the whole show go?', remove: 'Remove', keep: 'Keep',
    favorite: 'Someone has this as a favorite, so it stays.',
    ask: 'Ask to remove', askShow: 'Ask to remove whole show', askTitle: name => `Ask to remove ${name}?`,
    askText: 'Everyone can then vote remove or keep. The admin has the last word.',
    // a vote on a show is always about all of it, so that is said wherever one can vote
    whole: n => n > 1 ? `This removes the whole show, all ${n} seasons, not just one season or episode.` : n === 1 ? 'This removes the whole show, not just one episode.' : 'This removes the whole show, not just one season or episode.',
    seasons: n => n > 1 ? `all ${n} seasons` : n === 1 ? '1 season' : '',
    asked: 'Asked. Everyone can vote on it now.', full: n => `You have ${n === 1 ? '1 open ask' : n + ' open asks'}, and that is the most at one time. Take one back, or wait until the admin has decided.`, fullShort: 'You have as many open asks as you can have at one time.',
    voteRemove: 'Vote remove', voteKeep: 'Vote keep', voteRemoveShow: 'Vote remove whole show', voteKeepShow: 'Vote keep whole show', voted: 'Your vote is in.', unvoted: 'Your vote is taken back.',
    wish: 'Keep it', wishes: n => n === 1 ? '1 wants to keep this' : `${n} want to keep this`, wished: 'The admin sees that you want to keep it.', unwished: 'Taken back.',
    letGo: 'Let it go', wentOn: name => `${name} still leaves.`, kept: 'Kept', keptNow: name => `${name} is off the list and stays.`, stop: 'Stop keeping', stopped: name => `Maintainerr’s rules count for ${name} again.`,
    unfinished: 'You haven’t finished this', unfinishedCard: 'Not finished yet',
    frees: size => `Frees ${size}`, total: size => `${size} in all`,
    outcomes: 'What came of your asks',
    outcome: { Approved: d => d === null ? 'It leaves. No date yet.' : d <= 0 ? 'Leaves today' : `Leaves in ${d === 1 ? '1 day' : d + ' days'}`, Declined: () => 'Declined, it stays', Kept: () => 'It stays', LetGo: d => d === null ? 'It still leaves. No date yet.' : d <= 0 ? 'It still leaves, today' : `It still leaves, in ${d === 1 ? '1 day' : d + ' days'}` },
    play: 'Play', more: 'More', approve: 'Approve', decline: 'Decline', cancel: 'Cancel', close: 'Close',
    approved: (name, d, show) => (show ? 'The whole show ' : '') + (d ? `${name} leaves in ${d} days.` : `${name} is on the Leaving soon list.`),
    declined: name => `${name} stays.`,
    onHome: 'Open votes on my home page', nowHome: 'Open votes are on your home page.', nowIcon: 'Open votes are behind the icon at the top now.',
    noVotes: 'No open votes. To ask for a removal, open a movie you have watched, or a show you have seen an episode of.',
    noLeaving: 'Nothing is leaving.',
    undo: 'Undo', undone: name => `${name} is off the list and stays.`,
    notTaken: 'Maintainerr didn’t take it, so nothing has changed. Try again in a moment.', noList: 'Maintainerr has no Leaving soon list for this library, so the vote stays open.',
    failed: 'That didn’t work. Try again in a moment.'
  };

  // ---------- small helpers ----------
  const root = document.documentElement;
  const esc = s => String(s ?? '').replace(/[&<>"']/g, c => `&#${c.charCodeAt(0)};`);
  const tv = () => root.classList.contains('layout-tv');          // the TV layout has its own way of moving focus. Not covered yet
  const signedIn = () => !!window.ApiClient?.getCurrentUserId?.();
  const calm = () => matchMedia('(prefers-reduced-motion: reduce)').matches;
  const day = iso => new Date(iso).toLocaleDateString(undefined, { day: 'numeric', month: 'short' });
  const icon = (name, more = '') => `<span class="material-icons ${name} ${more}" aria-hidden="true"></span>`;
  const linkTo = t => `#/details?id=${encodeURIComponent(t.Id)}&serverId=${encodeURIComponent(ApiClient.serverId())}`;
  const picture = (t, height) => t.ImageTag ? ApiClient.getUrl(`Items/${t.ImageId || t.Id}/Images/Primary`, { fillHeight: height, quality: 96, tag: t.ImageTag }) : '';
  const isShow = t => t.Type === 'Series';
  // 1 GB is 1024 MB, as Jellyfin counts
  const room = bytes => { let n = bytes / 1024 ** 3, unit = 'GB'; if (n >= 1024) { n /= 1024; unit = 'TB'; } else if (n < .1) { n *= 1024; unit = 'MB'; } return `${(n >= 10 || unit === 'MB' ? Math.max(1, Math.round(n)) : Math.round(n * 10) / 10).toLocaleString()} ${unit}`; };
  const hasDays = t => typeof t.Days === 'number';                // a list without a date yet, for example while Maintainerr is set to do nothing

  // ---------- the server ----------
  const read = path => ApiClient.getJSON(ApiClient.getUrl('LastCall/' + path));
  const write = (type, path, body = {}) => ApiClient.ajax({ type, url: ApiClient.getUrl('LastCall/' + path), data: JSON.stringify(body), contentType: 'application/json', dataType: 'json' });

  let state = null, asking = null, sizes = {};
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
  const leavingCard = (t, i) => {
    const say = [t.Unfinished && T.unfinished, hasDays(t) && T.left(t.Days)].filter(Boolean).join(', ');
    return card(t, i, t.Unfinished ? T.unfinishedCard : hasDays(t) ? T.leaves(day(t.Date)) : t.Year, mark(t), say || t.Year);
  };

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
    `<button is="emby-button" type="button" class="raised emby-button lastcall-plain lastcall-vote" data-vote="${k}" aria-pressed="${v.Mine === k}">${icon('check')}<span>${word}</span></button>`).join('')}</span>`;
  const wish = (l, id, name) => `<span class="lastcall-buttons" data-id="${esc(id)}" data-name="${esc(name)}"><button is="emby-button" type="button" class="raised emby-button lastcall-plain lastcall-vote lastcall-wish" aria-pressed="${!!l.Mine}" aria-label="${T.wish} · ${esc(name)}">${icon('check')}<span>${T.wish}</span></button></span>`;
  const question = v => isShow(v) ? T.questionShow : T.question;
  const bar = v => { const all = v.Remove + v.Keep; return `<div class="itemProgressBar lastcall-tally" aria-hidden="true"><div class="itemProgressBarForeground" style="width:${all ? Math.round(v.Remove / all * 100) : 0}%"></div></div>`; };

  async function showItem(page) {
    const id = pageId(); if (!id) return;
    const item = await read('Items/' + encodeURIComponent(id)).catch(() => null);
    if (pageId() !== id) return;                                     // you were quicker than the server
    const name = item?.Name || '';

    // the note, first thing in the text of the page. It sits in Jellyfin's own text block, so it is left or centred like the rest of it
    const text = page.querySelector('.detailSectionContent'); let note = page.querySelector('.lastcall-note'), html = '';
    if (item?.Leaving) {
      const l = item.Leaving, more = [l.Unfinished && `<strong>${T.unfinished}.</strong>`, typeof l.Days === 'number' ? T.leavesIn(l.Days, day(l.Date)) : T.leavesSoon].filter(Boolean).join(' ');
      html = `${icon('schedule')}<span class="lastcall-ask-line">${more}${l.Wishes ? ` <span class="secondaryText lastcall-wishes">${T.wishes(l.Wishes)}</span>` : ''}</span>${l.CanWish ? wish(l, id, name) : ''}`;
    }
    else if (item?.Vote?.Favorite) html = `${icon('favorite')}<span>${T.favorite}</span>`;
    else if (item?.Vote) html = `<span class="lastcall-ask-line"><strong>${question(item)}</strong> <span class="secondaryText">${[isShow(item) && T.seasons(item.Seasons), T.tally(item.Vote.Remove, item.Vote.Keep)].filter(Boolean).join(' · ')}</span></span>${votes(item.Vote, id, name)}`;
    if (!html) note?.remove();
    else if (text) { if (!note) { note = document.createElement('div'); note.className = 'lastcall-note'; text.prepend(note); } if (note.dataset.now !== html) { note.dataset.now = html; note.innerHTML = `<div class="lastcall-note-in">${html}</div>`; } }

    // the icon, in the row of icons Jellyfin already has
    const buttons = page.querySelector('.mainDetailButtons'); let ask = page.querySelector('.lastcall-ask');
    if (!item?.CanAsk) ask?.remove();
    else if (buttons) {
      if (!ask) {
        const hold = document.createElement('div');
        hold.innerHTML = '<button is="emby-button" type="button" class="button-flat emby-button detailButton lastcall-ask"><div class="detailButton-content">' + icon('event_busy', 'detailButton-icon') + '</div></button>';
        ask = hold.firstElementChild; buttons.insertBefore(ask, buttons.querySelector('.btnMoreCommands'));
      }
      ask.title = isShow(item) ? T.askShow : T.ask; ask.setAttribute('aria-label', ask.title);
      ask.onclick = () => openAsk(id, item);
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

  function openAsk(id, item) {
    const name = item.Name, no = item.Favorite ? T.favorite : item.AsksFull ? T.full(item.AsksFull) : '';
    if (no) return openDialog(small(esc(name), no, button('lastcall-plain lastcall-shut', T.close, 'autofocus')), SMALL);
    // For a show, first of all: it is the whole show. In a box with a sign, so it stands out without colour too
    const whole = isShow(item) ? `<p class="lastcall-whole">${icon('warning')}<strong>${T.whole(item.Seasons)}</strong></p>` : '';
    openDialog(small(esc(T.askTitle(name)), whole + T.askText, button('button-submit lastcall-do', T.ask, 'autofocus') + button('lastcall-plain lastcall-shut', T.cancel)), SMALL, e => {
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
    const { Admin: admin, Votes: open, Leaving: leaving, Decided: decided = [], Kept: kept = [] } = state, block = (title, rows, none, more = '') => `<div class="verticalSection lastcall-block"><div class="lastcall-head"><h2 class="sectionTitle">${title}</h2>${more}</div>${rows.length ? `<div class="paperList">${rows.join('')}</div>` : `<p class="secondaryText">${none}</p>`}</div>`;
    // each user's own choice, with Jellyfin's own checkbox, so it looks like every other setting in the theme
    const choice = `<label class="lastcall-choice"><input type="checkbox" is="emby-checkbox" class="lastcall-home"${state.Row ? ' checked' : ''}><span>${T.onHome}</span></label>`;
    const decide = name => `<span class="lastcall-buttons"><button is="emby-button" type="button" class="raised button-submit emby-button lastcall-decide" data-do="Approve" aria-label="${T.approve} · ${esc(name)}">${T.approve}</button><button is="emby-button" type="button" class="raised emby-button lastcall-plain lastcall-decide" data-do="Decline" aria-label="${T.decline} · ${esc(name)}">${T.decline}</button></span>`;
    // Only the admin gets these. What a vote put there can be undone, and when somebody wants to keep a title, it is a choice of two.
    const act = (what, word, name) => `<button is="emby-button" type="button" class="raised emby-button lastcall-plain lastcall-act" data-do="${what}" aria-label="${word} · ${esc(name)}">${word}</button>`;
    const settle = t => `<span class="lastcall-buttons">${t.Wishes ? act('Keep', T.keep, t.Name) + act('LetGo', T.letGo, t.Name) : t.Undo ? act('Undo', T.undo, t.Name) : act('Keep', T.keep, t.Name)}</span>`;
    // Its place is kept free until the sizes are there, so nothing moves when they arrive
    const size = t => admin ? `<div class="lastcall-size" data-size="${esc(t.Id)}">${sizeOf(t.Id)}</div>` : '';
    const about = v => isShow(v) ? `<div class="lastcall-about">${[`<strong>${T.questionShow}</strong>`, T.seasons(v.Seasons)].filter(Boolean).join(' · ')}</div>` : '';
    const lines = t => [t.Unfinished && `<strong>${T.unfinished}</strong>`, hasDays(t) ? T.leaves(day(t.Date)) : esc(t.Year)].filter(Boolean).join(' · ') + (t.Wishes ? `<div class="lastcall-wishes">${T.wishes(t.Wishes)}</div>` : '') + size(t);
    const sorted = admin ? [...open].sort((a, b) => a.Favorite - b.Favorite || (b.Remove - b.Keep) - (a.Remove - a.Keep)) : open;
    return block(admin ? T.yours : T.votes, sorted.map(v => listRow(v, about(v) + (v.Favorite ? T.favorite : T.tally(v.Remove, v.Keep)) + size(v) + (v.Favorite ? '' : bar(v)), v.Favorite ? '' : admin ? decide(v.Name) : votes(v, v.Id, v.Name))), T.noVotes, choice)
      + (decided.length ? block(T.outcomes, decided.map(t => listRow(t, T.outcome[t.Verdict]?.(hasDays(t) ? t.Days : null) ?? '', ''))) : '')
      + block(T.leaving, leaving.map(t => listRow(t, lines(t), (hasDays(t) ? `<span class="lastcall-left">${T.left(t.Days)}</span>` : '') + (admin ? settle(t) : t.CanWish ? wish(t, t.Id, t.Name) : ''))), T.noLeaving, admin ? `<span class="lastcall-total secondaryText">${total()}</span>` : '')
      + (kept.length ? block(T.kept, kept.map(t => listRow(t, esc(t.Year), `<span class="lastcall-buttons">${act('Stop', T.stop, t.Name)}</span>`))) : '');
  }
  // How much room each title takes, for the admin. The server may have to add up a long show, so this comes after the window and is filled in
  const dated = id => { const l = state.Leaving.find(t => t.Id === id); return !l || hasDays(l); };
  const sizeOf = id => !sizes[id] ? '' : dated(id) ? T.frees(room(sizes[id])) : room(sizes[id]);
  const total = () => { const all = state.Leaving.reduce((sum, t) => sum + (sizes[t.Id] || 0), 0); return all ? T.total(room(all)) : ''; };
  async function weigh() {
    if (!state?.Admin) return;
    sizes = await read('Sizes').catch(() => sizes);
    const open = document.querySelector('.lastcall-window'); if (!open) return;
    for (const s of open.querySelectorAll('.lastcall-size')) s.textContent = sizeOf(s.dataset.size);
    const all = open.querySelector('.lastcall-total'); if (all) all.textContent = total();
  }
  async function openWindow() {
    try { await load(); } catch { return toast(T.failed); }
    const dlg = openDialog(`<div class="formDialogHeader formDialogHeader-clear"><button is="paper-icon-button-light" type="button" class="paper-icon-button-light lastcall-shut" autofocus title="${T.close}" aria-label="${T.close}">${icon('arrow_back')}</button><h3 class="formDialogHeaderTitle">${T.name}</h3></div>
      <div class="formDialogContent smoothScrollY"><div class="dialogContentInner dialog-content-centered lastcall-window">${windowHtml()}</div></div>`, 'dialog-fixedSize dialog-small lastcall-large', async e => {
      const b = e.target.closest('.lastcall-decide, .lastcall-act'); if (!b) return onVote(e);
      const line = b.closest('.lastcall-item'), { id, name } = line.dataset, what = b.dataset.do;
      if (what !== 'LetGo') line.classList.add('lastcall-gone');
      if (!await change(b, () => write('POST', `${{ Approve: 'Votes', Decline: 'Votes', Stop: 'Kept' }[what] || 'Leaving'}/${id}/${what}`))) return line.classList.remove('lastcall-gone');
      const now = state.Leaving.find(t => t.Id === id);
      toast({ Approve: () => T.approved(name, now?.Days, now && isShow(now)), Decline: () => T.declined(name), Undo: () => T.undone(name), Keep: () => T.keptNow(name), LetGo: () => T.wentOn(name), Stop: () => T.stopped(name) }[what]());
    });
    weigh();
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
    try { await send(); await load(); await redraw(); return true; } catch (e) { toast({ 502: T.notTaken, 422: T.noList, 429: T.fullShort }[e?.status] || T.failed); return false; } finally { for (const x of all) x.disabled = false; }
  }
  // Pressing your own vote again takes it back.
  function onVote(e) {
    const b = e.target.closest('.lastcall-vote'); if (!b) return Promise.resolve(false);
    return change(b, () => say(b.closest('[data-id]').dataset.id, b.dataset.vote, b.getAttribute('aria-pressed') === 'true'));
  }
  // what is "remove" or "keep" for a vote, and nothing for "Keep it" on a title that is leaving
  const say = (id, what, back) => what ? back ? write('DELETE', `Votes/${id}`) : write('POST', `Votes/${id}`, { Vote: what }) : write(back ? 'DELETE' : 'POST', `Leaving/${id}/Wish`);
  async function redraw() {
    const open = document.querySelector('.lastcall-window'); if (open) { const at = open.contains(document.activeElement) && document.activeElement.closest('.lastcall-item')?.dataset.id, what = document.activeElement?.dataset.vote; open.innerHTML = windowHtml(); if (at) [...open.querySelectorAll('.lastcall-item')].find(r => r.dataset.id === at)?.querySelector(what ? `[data-vote="${what}"]` : 'button')?.focus({ preventScroll: true }); if ([...state.Votes, ...state.Leaving].some(t => !sizes[t.Id])) weigh(); }
    door();
    const page = nowPage();
    await Promise.all([page && showItem(page), ...[...document.querySelectorAll('.lastcall-row .itemsContainer')].map(l => l.refreshItems?.())]);
  }

  // ---------- the icon in the top bar ----------
  // For a user it stands in for the home row, so it is there whenever they have switched the row off. For the admin it is also there while something waits for a decision.
  const BALLOT = '<svg viewBox="0 0 24 24"><path fill-rule="evenodd" d="M8.500 1.500h7A1.500 1.500 0 0 1 17 3v10.500H7V3a1.500 1.500 0 0 1 1.500-1.500zM10.300 4.700v5.600L14.800 7.500zM3.800 11H5.300v4.200h13.400V11h1.500l1.800 4.200V20.500a2 2 0 0 1-2 2H4a2 2 0 0 1-2-2v-5.300z"/></svg>';   // a film going into a voting box
  // Jellyfin keeps its old header in the page in the Modern layout too, hidden. So the icon goes into the bar that is really on the screen.
  const topBar = () => [...document.querySelectorAll('.skinHeader .headerRight, .MuiAppBar-root .MuiToolbar-root > .MuiBox-root')].find(e => e.getClientRects().length);   // Legacy layout, Modern layout
  // The Modern bar belongs to React, which can throw it away and make a new one, as it does around a film. Then the icon goes back in.
  let wanted = false, soon = 0;
  new MutationObserver(() => {
    if (!wanted || soon || document.querySelector('.lastcall-door')) return;
    soon = requestAnimationFrame(() => { soon = 0; door(); });
  }).observe(root, { childList: true, subtree: true });
  function door() {
    const n = !state ? 0 : state.Admin ? state.Votes.filter(v => !v.Favorite).length : unanswered(state).length;
    let b = document.querySelector('.lastcall-door'); const news = !!state?.Decided?.length && !state.Leaving.length && !unanswered(state).length;   // with no row to open the window from, there would be no way to see what came of an ask
    wanted = !!state && signedIn() && !tv() && (!state.Row || (state.Admin && n > 0) || news); if (!wanted) return b?.remove();
    const bar = topBar();
    if (!b) {
      if (!bar) return;
      const hold = document.createElement('div');
      hold.innerHTML = `<button is="paper-icon-button-light" type="button" class="paper-icon-button-light headerButton headerButtonRight lastcall-door"><span class="material-icons lastcall-icon" aria-hidden="true">${BALLOT}</span><span class="lastcall-count"></span></button>`;
      b = hold.firstElementChild; b.addEventListener('click', openWindow);
    }
    if (bar && b.parentElement !== bar) bar.insertBefore(b, bar.querySelector(':scope > .headerUserButton'));
    b.title = news ? T.name : state.Admin ? T.yours : T.votes; b.setAttribute('aria-label', n ? `${b.title} · ${n}` : b.title);
    const count = b.querySelector('.lastcall-count'); count.textContent = n; count.hidden = !n;
  }

  // ---------- Jellyfin's own menu of a title: right click, a long press, or the three dots ----------
  // Jellyfin says nothing when it opens one, and the menu doesn't say whose it is. So the press before it is remembered, and the menu that follows belongs to that title.
  // If there is any doubt about which title it is, or Jellyfin has changed its menu, nothing is added.
  const MENU = ['multiSelect', 'addtoplaylist', 'addtocollection', 'queue', 'queuenext', 'resume', 'shuffle', 'instantmix', 'edit', 'moremediainfo', 'delete', 'download', 'copy-stream', 'refresh'];
  let pressed = [], watching = false;
  const press = id => {
    if (!id || tv() || !signedIn()) return;
    if (!watching) { watching = true; new MutationObserver(all => { for (const m of all) for (const box of m.addedNodes) if (box.classList?.contains('dialogContainer')) try { onMenu(box); } catch (e) { console.warn('Last Call: this menu is new to me', e); } }).observe(document.body, { childList: true }); }
    const p = { id, until: Date.now() + 8000, item: null }; p.answer = read('Items/' + encodeURIComponent(id)).then(i => (p.item = i), () => null); pressed.push(p);
  };
  document.addEventListener('contextmenu', e => press(e.target.closest?.('[data-id][data-serverid]')?.dataset.id), true);
  document.addEventListener('command', e => { if (e.detail?.command === 'menu') press(e.target.closest?.('[data-id]')?.dataset.id); }, true);
  document.addEventListener('click', e => {
    const dots = e.target.closest?.('[data-action="menu"]'), more = e.target.closest?.('#itemDetailPage:not(.hide) .btnMoreCommands');
    if (dots) press(dots.closest('[data-id]')?.dataset.id); else if (more) press(pageId()); else pressed = [];       // a press on anything else opens something else
  }, true);

  function onMenu(box) {
    const sheet = box.querySelector('.actionSheet'), list = sheet?.querySelector('.actionSheetScroller'); if (!list || !pressed.length) return;
    if (!MENU.some(k => list.querySelector(`.actionSheetMenuItem[data-id="${k}"]`))) return;
    const now = pressed.filter(p => p.until > Date.now()), ids = new Set(now.map(p => p.id)); pressed = [];
    if (ids.size !== 1) return;
    const p = now.at(-1); if (p.item) return addSection(sheet, list, p.id, p.item, false);
    p.answer.then(() => { if (p.item && sheet.isConnected && !sheet.classList.contains('hide')) addSection(sheet, list, p.id, p.item, true); }).catch(() => {});
  }
  function menuOf(id, item) {
    const show = isShow(item), send = (what, back, word) => async () => { try { await say(id, what, back); await load(); await redraw(); toast(word); } catch { toast(T.failed); } };
    if (!show && item.Type !== 'Movie') return [];                   // never on a season or an episode, because a vote is about the whole show
    if (item.Leaving) return item.Leaving.CanWish ? [['event_available', T.wish, item.Leaving.Mine, send(null, item.Leaving.Mine, item.Leaving.Mine ? T.unwished : T.wished)]] : [];
    if (item.Favorite || item.Vote?.Favorite) return [];
    if (item.Vote) return [['remove', 'event_busy', show ? T.voteRemoveShow : T.voteRemove], ['keep', 'event_available', show ? T.voteKeepShow : T.voteKeep]].map(([what, sign, word]) => { const mine = item.Vote.Mine === what; return [sign, word, mine, send(what, mine, mine ? T.unvoted : T.voted)]; });
    return item.CanAsk ? [['event_busy', show ? T.askShow : T.ask, false, () => openAsk(id, item)]] : [];
  }
  function addSection(sheet, list, id, item, late) {
    const like = list.querySelector('.actionSheetMenuItem'), entries = menuOf(id, item); if (!like || !entries.length || list.querySelector('.lastcall-entry')) return;
    const hold = document.createElement('div'), before = sheet.offsetHeight, fixed = sheet.style.position === 'fixed', at = parseFloat(sheet.style.top) || 0, left = parseFloat(sheet.style.left) || 0;
    // the same HTML as the entries Jellyfin writes. A normal user's menu already ends with a line, so there it isn't drawn twice
    hold.innerHTML = (list.lastElementChild?.classList.contains('actionsheetDivider') ? '' : '<div class="actionsheetDivider"></div>') + entries.map(([sign, word, mine], i) => `<button is="emby-button" type="button" class="${esc(like.className)} lastcall-entry" data-id="lastcall-${i}"${mine ? ' aria-pressed="true"' : ''}>
      <span class="actionsheetMenuItemIcon listItemIcon listItemIcon-transparent material-icons ${sign}" aria-hidden="true"></span><div class="listItemBody actionsheetListItemBody"><div class="listItemBodyText actionSheetItemText">${word}</div></div>${mine ? `<div class="listItemAside actionSheetItemAsideText">${icon('check')}</div>` : ''}</button>`).join('');
    const edge = 10;
    // The menu is on the screen already: it may grow, but what is under the pointer stays where it is
    if (late && fixed) sheet.style.maxWidth = `${innerWidth - left - edge}px`;
    if (late) sheet.style.maxHeight = `${Math.max(before, fixed ? innerHeight - at - edge : before + (innerHeight - before) - 2 * edge)}px`;
    list.append(...hold.childNodes);
    const grown = sheet.offsetHeight - before;
    if (fixed && !late) { sheet.style.top = `${Math.max(edge, Math.min(at, innerHeight - sheet.offsetHeight - edge))}px`; sheet.style.left = `${Math.max(edge, Math.min(left, innerWidth - sheet.offsetWidth - edge))}px`; }
    else if (!fixed && late && grown > 0) { const down = Math.min(grown / 2, Math.max(0, (innerHeight - sheet.offsetHeight) / 2 - edge)); sheet.style.position = 'relative'; sheet.style.top = `${down}px`; }
    // Jellyfin closes the menu on a press by itself. What was pressed is done after that, so a question of ours never meets the closing menu
    let run = null; const go = () => { const f = run; run = null; f?.(); };
    list.querySelectorAll('.lastcall-entry').forEach((b, i) => b.addEventListener('click', () => { run = entries[i][3]; setTimeout(go, 700); }));
    sheet.addEventListener('close', () => setTimeout(go, 0));
  }

  // ---------- Jellyfin's small message at the foot of the page ----------
  function toast(text) {
    let box = document.querySelector('.toastContainer'); if (!box) { box = document.createElement('div'); box.className = 'toastContainer'; document.body.append(box); }
    const t = document.createElement('div'); t.className = 'toast'; t.setAttribute('role', 'status'); t.textContent = text; box.append(t);
    setTimeout(() => t.classList.add('toastVisible'), 30); setTimeout(() => t.classList.add('toastHide'), 3600); setTimeout(() => t.remove(), 4000);
  }

  // ---------- start: Jellyfin says which page is on show ----------
  document.addEventListener('viewshow', e => {
    if (tv() || !signedIn()) return door();
    if (e.target.id === 'indexPage') showHome(e.target);
    if (e.target.id === 'itemDetailPage') showItem(e.target);
    load().then(door).catch(() => {});                               // no answer from the server part: everything stays as plain Jellyfin
  });
  document.addEventListener('click', e => { if (e.target.closest('.lastcall-note')) onVote(e); });
  window.LastCall = { open: openWindow, refresh: () => load().then(redraw) };
})();
