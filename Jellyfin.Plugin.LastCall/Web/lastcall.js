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
    letGo: 'Let it go', wentOn: name => `${name} still leaves.`, keptNow: name => `${name} is off the list and stays.`, stop: 'Stop keeping', stopped: name => `Maintainerr’s rules count for ${name} again.`,
    unfinished: 'You haven’t finished this', unfinishedCard: 'Not finished yet',
    frees: size => `Frees ${size}`, total: size => `${size} in all`,
    outcome: { Approved: d => d === null ? 'It leaves. No date yet.' : d <= 0 ? 'Leaves today' : `Leaves in ${d === 1 ? '1 day' : d + ' days'}`, Declined: () => 'Declined, it stays', Kept: () => 'It stays', LetGo: d => d === null ? 'It still leaves. No date yet.' : d <= 0 ? 'It still leaves, today' : `It still leaves, in ${d === 1 ? '1 day' : d + ' days'}` },
    play: 'Play', more: 'More', approve: 'Approve', decline: 'Decline', cancel: 'Cancel', close: 'Close',
    approved: (name, d, show) => (show ? 'The whole show ' : '') + (d ? `${name} leaves in ${d} days.` : `${name} is on the Leaving soon list.`),
    declined: name => `${name} stays.`,
    onHome: 'Open votes on my home page', nowHome: 'Open votes are on your home page.', nowIcon: 'Open votes are behind the icon at the top now.',
    noVotes: 'No open votes. To ask for a removal, open a movie you have watched, or a show you have seen an episode of.',
    noLeaving: 'Nothing is leaving.',
    undo: 'Undo', undone: name => `${name} is off the list and stays.`,
    notTaken: 'Maintainerr didn’t take it, so nothing has changed. Try again in a moment.', noList: 'Maintainerr has no Leaving soon list for this library, so the vote stays open.',
    failed: 'That didn’t work. Try again in a moment.',

    // the window's tabs, and what each one can be narrowed down to
    tabs: { reports: 'Reports', votes: 'Votes', leaving: 'Leaving soon', kept: 'Kept' }, shortTabs: { leaving: 'Leaving' },
    filters: { open: 'Open', busy: 'Being replaced', closed: 'Closed', all: 'All', wanted: 'Someone wants to keep', unfinished: 'Not finished' }, show: 'Show',
    none: { busy: 'Nothing is being replaced.', closed: 'Nothing is closed yet.', closedMine: 'Nothing of yours was closed in the last 7 days.', wanted: 'Nobody has asked to keep a title.', unfinished: 'You have begun none of these.', kept: 'Nothing is kept. Press Keep on a leaving title and it goes here.', loading: 'One moment.' },
    noReports: 'Nothing is reported.', howReport: 'To report a bad copy, open the movie, the season or the episode and press the flag.',
    closedAs: { Approved: 'Approved, it leaves', Declined: 'Declined, it stays', Undone: 'Taken off the list again', Replaced: 'Replaced with a new copy', Fixed: 'Fixed', ReportDeclined: 'Declined, the copy stays', ReportClosed: 'Closed without a new copy' },

    // a report is about one copy: a movie, an episode or a season. Never a whole show
    report: 'Report a problem', reportTitle: 'What is wrong with this copy?', send: 'Send report',
    reasons: { ThreeD: () => 'It’s in 3D', Wrong: type => ({ Episode: 'It’s the wrong episode', Season: 'It’s the wrong season' })[type] || 'It’s the wrong movie', Other: () => 'Something else' },
    hints: { ThreeD: () => 'Two pictures, side by side or one above the other.', Wrong: type => ({ Episode: 'Another episode plays.', Season: 'The episodes belong to another season or show.' })[type] || 'Another movie plays.', Other: () => 'Say in the note what it is.' },
    note: 'Note, if it helps', noteHint: 'Only the admin reads this.',
    seasonOnly: n => n > 1 ? `This reports the whole season, all ${n} episodes. Is only one of them wrong? Then open that episode.` : 'This reports the whole season.',
    reported: 'Reported. The admin decides what happens.', joined: 'The admin sees that you have it too.', unreported: 'Your report is taken back.',
    isReported: (word, season) => `${season ? 'The whole season is reported' : 'Reported'}: ${word[0].toLowerCase()}${word.slice(1)}.`, isReportedOther: season => season ? 'A problem with the whole season is reported.' : 'A problem is reported.',
    looksAt: 'The admin will look at it.', replacing: 'This copy is being replaced.', replacingMore: 'It can be gone for a while until the new one is in.',
    same: 'Same here', sameMenu: 'Reported already · same here',
    reportsFull: n => `You have ${n === 1 ? '1 open report' : n + ' open reports'}, and that is the most at one time. Wait until the admin has looked at one.`, reportsFullShort: 'You have as many open reports as you can have at one time.', reportedBefore: 'You reported this copy before, and the admin keeps it. A new copy can be reported again.',
    ended: { Replaced: 'You reported the old copy. This is the new one.', Fixed: 'You reported this copy. The admin says it’s fixed.', Declined: 'You reported this copy. The admin looked at it and keeps it.', Closed: 'You reported this copy. The admin closed the report.' },
    endedRow: { Replaced: 'Your report · A new copy is in', Fixed: 'Your report · Fixed', Declined: 'Your report · Declined, this copy stays', Closed: 'Your report · Closed without a new copy' },
    rowOpen: 'The admin will look at it', rowReplacing: 'Being replaced. It comes back when the new copy is in.',
    // the admin's side
    reports: n => n === 1 ? '1 report' : `${n} reports`, copies: n => n > 1 ? `and ${n - 1} more ${n === 2 ? 'download' : 'downloads'}` : '', episodes: n => n === 1 ? '1 episode' : `${n} episodes`,
    replace: 'Replace', fixed: 'Fixed', check: 'Check for others', checking: 'Looking for other copies. This can take a minute.', searchAgain: 'Search again', closeReport: 'Close report',
    others: o => !o.All ? 'No other copy found.' : `${o.All === 1 ? '1 other copy' : o.All + ' other copies'} found` + (o.ThreeD ? o.ThreeD === o.All ? (o.All === 1 ? ', also in 3D.' : ', all in 3D.') : `, ${o.ThreeD} in 3D.` : '.'),
    byHand: 'Imported by hand, so it can’t be blocked.', again: 'Second report for this title. If a tool such as Tdarr changes files after the download, a new copy will have the same fault.',
    waiting: (since, blocked) => `${blocked ? 'The old copy is blocked and deleted' : 'The old copy is deleted, but not blocked'}. ${since}, still waiting for a new one.`, since: h => h < 1 ? 'Started just now' : h === 1 ? 'Started 1 hour ago' : `Started ${h} hours ago`,
    notFound: 'No new copy after 24 hours. Nobody can watch it right now.',
    replaceTitle: name => `Replace ${name}?`, replaceText: app => `This copy is blocked and deleted, and ${app} looks for a new one. Nobody can watch it until that is in. You can’t undo this.`, replaceTextByHand: app => `This copy is deleted, and ${app} looks for a new one. Nobody can watch it until that is in. You can’t undo this.`,
    goesSeason: (n, size) => `All ${n} episodes of this season go${size ? `, ${size} in all` : ''}.`, goesTwin: all => `One file holds episodes ${all.slice(0, -1).join(', ')} and ${all.at(-1)}, so ${all.length === 2 ? 'both' : 'all of them'} go.`, mayReturn: 'This copy can’t be blocked, so the same one may come back.', mayLose: 'No other copy was found, so you may be left without it.', may3D: 'Every other copy found is in 3D too.',
    replacedNow: (name, app) => `${app} is looking for a new copy of ${name}.`, fixedNow: name => `The report for ${name} is closed as fixed.`, declinedReport: name => `${name} stays as it is.`, searching: app => `${app} is searching again.`, closed: 'The report is closed.',
    notDeleted: 'The file couldn’t be deleted, so nothing has changed. Look at Radarr or Sonarr, then try again.', notKnown: 'Radarr or Sonarr doesn’t know this title, so it can’t be replaced from here.',
    unknown: app => `${app} doesn’t have this title with this file, so it can’t be replaced from here.`, notYet: app => `${app} hasn’t said yet which file this is. Without that it can’t be replaced.`, noAnswer: 'Radarr or Sonarr gives no answer. Try again in a moment.',
    changed: 'The file has changed since this was shown, so nothing was deleted. Look at it again first.', partlyByHand: 'Some of these episodes were imported by hand. Those can’t be blocked.',
    missing: (n, all) => `${n} of ${all} episodes ${n === 1 ? 'is' : 'are'} still missing.`, stuck: n => n === 1 ? '1 file couldn’t be deleted and is still there.' : `${n} files couldn’t be deleted and are still there.`,
    fresh: 'New result', older: 'Older ones are in the history, in the settings of Last Call.'
  };

  // ---------- small helpers ----------
  const root = document.documentElement;
  const esc = s => String(s ?? '').replace(/[&<>"']/g, c => `&#${c.charCodeAt(0)};`);
  const tv = () => root.classList.contains('layout-tv');          // the TV layout has its own way of moving focus. Not covered yet
  const signedIn = () => !!window.ApiClient?.getCurrentUserId?.();
  const calm = () => matchMedia('(prefers-reduced-motion: reduce)').matches;
  const day = iso => new Date(iso).toLocaleDateString(undefined, { day: 'numeric', month: 'short' });
  const icon = (name, more = '') => `<span class="material-icons ${name} ${more}" aria-hidden="true"></span>`;
  const linkTo = t => `#/details?id=${encodeURIComponent(t.ItemId || t.Id)}&serverId=${encodeURIComponent(ApiClient.serverId())}`;
  const picture = (t, height) => t.ImageTag ? ApiClient.getUrl(`Items/${t.ImageId || t.ItemId || t.Id}/Images/Primary`, { fillHeight: height, quality: 96, tag: t.ImageTag }) : '';
  const isShow = t => t.Type === 'Series';
  const appOf = t => t.Type === 'Movie' ? 'Radarr' : 'Sonarr';
  const why = (reason, type) => (T.reasons[reason] || T.reasons.Other)(type);
  // 1 GB is 1024 MB, as Jellyfin counts
  const room = bytes => { let n = bytes / 1024 ** 3, unit = 'GB'; if (n >= 1024) { n /= 1024; unit = 'TB'; } else if (n < .1) { n *= 1024; unit = 'MB'; } return `${(n >= 10 || unit === 'MB' ? Math.max(1, Math.round(n)) : Math.round(n * 10) / 10).toLocaleString()} ${unit}`; };
  const hasDays = t => typeof t.Days === 'number';                // a list without a date yet, for example while Maintainerr is set to do nothing

  // ---------- the server ----------
  const read = path => ApiClient.getJSON(ApiClient.getUrl('LastCall/' + path));
  // Whatever is sent can change what a title's menu offers. So nothing read before it, or while it was on its way, is used afterwards
  const write = async (type, path, body = {}) => {
    forget();
    try { return await ApiClient.ajax({ type, url: ApiClient.getUrl('LastCall/' + path), data: JSON.stringify(body), contentType: 'application/json', dataType: 'json' }); } finally { forget(); }
  };

  let state = null, asking = null, sizes = {};
  // Several parts of a page ask at the same moment. They share one request.
  function load() {
    asking ??= read('State').then(s => (state = s)).finally(() => { asking = null; });
    return asking;
  }

  // What the menu of one title needs. It is read before the menu opens, and the answer is good for a few seconds. One request per title at a time.
  // Forgetting starts a new map, so an answer that is still on its way ends up in the old one, where nobody looks.
  const GOOD = 5000;
  let known = new Map(), reader = null;
  function forget() { known = new Map(); }
  function about(id) {
    const user = ApiClient.getCurrentUserId(); if (user !== reader) { reader = user; forget(); }
    const old = known.get(id); if (old && (!old.item || Date.now() - old.at < GOOD)) return old;
    const now = { item: null, at: 0, answer: null }, here = known; here.set(id, now);
    now.answer = read('Items/' + encodeURIComponent(id)).then(i => { now.at = Date.now(); now.item = i; if (!i) here.delete(id); }, () => { here.delete(id); });   // an answer that failed isn't kept
    return now;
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
  function row(cls, title, items, html, tab) {
    const box = document.createElement('div');
    box.className = `verticalSection hide lastcall-row ${cls}`;      // hidden until it has something to show, and Jellyfin hides it again when it runs empty
    box.innerHTML = `<div class="sectionTitleContainer sectionTitleContainer-cards padded-left">
        <a is="emby-linkbutton" href="#" class="more button-flat button-flat-mini sectionTitleTextButton lastcall-open"><h2 class="sectionTitle sectionTitle-cards">${title}</h2>${icon('chevron_right')}</a>
      </div>
      <div is="emby-scroller" class="padded-top-focusscale padded-bottom-focusscale" data-centerfocus="true"><div is="emby-itemscontainer" class="itemsContainer scrollSlider focuscontainer-x"></div></div>`;
    box.querySelector('.lastcall-open').addEventListener('click', e => { e.preventDefault(); openWindow(tab); });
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
      row('lastcall-leaving', T.leaving, s => s.Leaving, leavingCard, 'leaving'),
      row('lastcall-votes', T.votes, s => s.Row ? unanswered(s) : [], (v, i) => card(v, i, T.tally(v.Remove, v.Keep)), 'votes')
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
    const lines = [problemLine(item)];
    if (item?.Leaving) {
      const l = item.Leaving, more = [l.Unfinished && `<strong>${T.unfinished}.</strong>`, typeof l.Days === 'number' ? T.leavesIn(l.Days, day(l.Date)) : T.leavesSoon].filter(Boolean).join(' ');
      html = `${icon('schedule')}<span class="lastcall-ask-line">${more}${l.Wishes ? ` <span class="secondaryText lastcall-wishes">${T.wishes(l.Wishes)}</span>` : ''}</span>${l.CanWish ? wish(l, id, name) : ''}`;
    }
    else if (item?.Vote?.Favorite) html = `${icon('favorite')}<span>${T.favorite}</span>`;
    else if (item?.Vote) html = `<span class="lastcall-ask-line"><strong>${question(item)}</strong> <span class="secondaryText">${[isShow(item) && T.seasons(item.Seasons), T.tally(item.Vote.Remove, item.Vote.Keep)].filter(Boolean).join(' · ')}</span></span>${votes(item.Vote, id, name)}`;
    if (html) lines.push(html);
    html = lines.filter(Boolean).map(x => `<div class="lastcall-line"><div class="lastcall-note-in">${x}</div></div>`).join('');
    if (!html) note?.remove();
    else if (text) { if (!note) { note = document.createElement('div'); note.className = 'lastcall-note'; text.prepend(note); } if (note.dataset.now !== html) { note.dataset.now = html; note.innerHTML = html; } }

    // the icons, in the row of icons Jellyfin already has
    const buttons = page.querySelector('.mainDetailButtons');
    const put = (cls, sign, word, press) => {
      let b = page.querySelector('.' + cls); if (!word) return b?.remove();
      if (!buttons) return;
      if (!b) {
        const hold = document.createElement('div');
        hold.innerHTML = `<button is="emby-button" type="button" class="button-flat emby-button detailButton ${cls}"><div class="detailButton-content">${icon(sign, 'detailButton-icon')}</div></button>`;
        b = hold.firstElementChild; buttons.insertBefore(b, buttons.querySelector('.btnMoreCommands'));
      }
      b.title = word; b.setAttribute('aria-label', word); b.onclick = press;
    };
    put('lastcall-ask', 'event_busy', item?.CanAsk && (isShow(item) ? T.askShow : T.ask), () => openAsk(id, item));
    put('lastcall-report', 'flag', item?.CanReport && T.report, () => openReport(id, item));
    if (!page.lastcallListens) {                                     // marking it watched, or a favorite, changes what you may ask
      page.lastcallListens = true;
      page.addEventListener('click', e => { if (e.target.closest('.btnPlaystate, .btnUserRating')) setTimeout(() => showItem(page), 700); });
    }
  }
  // What everyone sees while a copy is reported, and for the reporters how it ended. Never who reported it
  const same = (r, name) => `<span class="lastcall-buttons" data-id="${esc(r.Id)}" data-name="${esc(name)}"><button is="emby-button" type="button" class="raised emby-button lastcall-plain lastcall-vote lastcall-same" aria-pressed="${!!r.Mine}" aria-label="${T.same} · ${esc(name)}">${icon('check')}<span>${T.same}</span></button></span>`;
  function problemLine(item) {
    const r = item?.Report, season = r?.Type === 'Season' && item.Type !== 'Season';
    if (!r) return item?.Ended && T.ended[item.Ended] ? `${icon({ Replaced: 'autorenew', Fixed: 'check_circle' }[item.Ended] || 'flag')}<span>${T.ended[item.Ended]}</span>` : '';
    if (r.Stage !== 'Open') return `${icon('autorenew')}<span><strong>${T.replacing}</strong> ${T.replacingMore}</span>`;
    return `${icon('flag')}<span class="lastcall-ask-line"><strong>${r.Reason === 'Other' ? T.isReportedOther(season) : T.isReported(why(r.Reason, r.Type), season)}</strong> <span class="secondaryText">${T.looksAt}</span></span>${r.CanJoin ? same(r, item.Name) : ''}`;
  }
  const nowPage = () => document.querySelector('#itemDetailPage:not(.hide)');

  // ---------- dialogs: Jellyfin's own, large for the list, small for a question ----------
  let shut = null;
  // With "over" it lies on top of the one that is open, and that one is back when it closes
  function openDialog(html, cls, onClick, over) {
    const under = over ? shut : null; while (shut && !under) shut(true);      // gone at once, so there are never two windows in the page
    const before = document.activeElement, back = document.createElement('div'), box = document.createElement('div'), large = cls.includes('dialog-fixedSize');
    back.className = 'dialogBackdrop'; box.className = 'dialogContainer';
    box.innerHTML = `<div class="focuscontainer dialog smoothScrollY formDialog opened ${cls}" role="dialog" aria-modal="true" aria-label="${T.name}">${html}</div>`;
    document.body.append(back, box); void back.offsetWidth; back.classList.add('dialogBackdropOpened');
    const dlg = box.firstElementChild, stop = new AbortController();
    if (!calm()) dlg.style.animation = `${large ? 'slideup' : 'scaleup'} 180ms ease-out both`;
    document.body.classList.add('noScroll');
    const close = now => {
      if (shut !== close) return; shut = under; stop.abort();
      if (!under) document.body.classList.remove('noScroll'); back.classList.remove('dialogBackdropOpened'); box.style.pointerEvents = 'none';
      if (!calm()) dlg.style.animation = `${large ? 'slidedown' : 'fadeout'} 140ms ease-out both`;
      const away = () => { box.remove(); back.remove(); }; now === true ? away() : setTimeout(away, calm() ? 0 : 200);
      if (before?.isConnected) before.focus({ preventScroll: true }); else if (under) document.querySelector('.lastcall-large .lastcall-shut')?.focus({ preventScroll: true });
    };
    shut = close;
    const listen = (on, what, fn) => on.addEventListener(what, fn, { signal: stop.signal });
    listen(box, 'click', e => { if (e.target === box || e.target.closest('.lastcall-shut')) return close(); if (e.target.closest('a[href^="#/"]')) return close(); onClick?.(e); });
    listen(document, 'keydown', e => {
      if (shut !== close) return;
      if (e.key === 'Escape') { e.preventDefault(); e.stopPropagation(); return close(); }
      if (e.key !== 'Tab') return;
      const all = [...dlg.querySelectorAll('a[href], button:not(:disabled), input:not(:disabled), textarea')], first = all[0], last = all[all.length - 1];
      if (e.shiftKey ? document.activeElement === first : document.activeElement === last) { e.preventDefault(); (e.shiftKey ? last : first)?.focus(); }
    });
    listen(window, 'hashchange', () => { close(); under?.(); });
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

  // ---------- report a problem ----------
  const sign = (word, strong = true) => `<p class="lastcall-whole">${icon('warning')}${strong ? `<strong>${word}</strong>` : `<span>${word}</span>`}</p>`;
  function openReport(id, item) {
    const no = item.ReportsFull ? T.reportsFull(item.ReportsFull) : item.ReportedBefore ? T.reportedBefore : '';
    if (no) return openDialog(small(esc(item.Name), no, button('lastcall-plain lastcall-shut', T.close, 'autofocus')), SMALL);
    const reasons = ['ThreeD', 'Wrong', 'Other'].filter(r => r !== 'ThreeD' || item.Type === 'Movie'); let reason = null;
    const dlg = openDialog(small(T.reportTitle, `<p class="lastcall-of">${esc(item.Name)}</p>${item.Type === 'Season' ? sign(T.seasonOnly(item.Episodes), false) : ''}
      <div class="lastcall-picks" role="group" aria-label="${T.reportTitle}">${reasons.map((r, i) => `<button is="emby-button" type="button" class="raised emby-button lastcall-plain lastcall-pick" data-reason="${r}" aria-pressed="false"${i ? '' : ' autofocus'}><span><b>${why(r, item.Type)}</b><small>${T.hints[r](item.Type)}</small></span>${icon('check')}</button>`).join('')}</div>
      <label class="lastcall-field"><span>${T.note}</span><textarea rows="2" maxlength="200" aria-describedby="lastcall-note-hint"></textarea></label><p class="secondaryText lastcall-hint" id="lastcall-note-hint">${T.noteHint}</p>`,
      button('button-submit lastcall-do', T.send, 'disabled') + button('lastcall-plain lastcall-shut', T.cancel)), SMALL + ' lastcall-form', e => {
      const pick = e.target.closest('.lastcall-pick'), b = e.target.closest('.lastcall-do');
      if (pick) { reason = pick.dataset.reason; for (const p of dlg.querySelectorAll('.lastcall-pick')) p.setAttribute('aria-pressed', p === pick); dlg.querySelector('.lastcall-do').disabled = false; }
      if (b && reason) change(b, () => write('POST', `Reports/${id}`, { Reason: reason, Note: dlg.querySelector('textarea').value.trim() }), { 429: T.reportsFullShort }).then(ok => { if (ok) { shut?.(); toast(T.reported); } });
    });
  }
  // The admin's last stop before a file goes. Which other copies there are is asked here too when it wasn't before, and Replace doesn't wait for it
  const looking = new Set();
  const found = t => looking.has(t.Id) ? T.checking : t.Others ? T.others(t.Others) : '';
  const poor = t => !t.Others ? '' : !t.Others.All ? T.mayLose : t.Others.ThreeD === t.Others.All && t.Reason === 'ThreeD' ? T.may3D : '';
  const problem = id => state?.Problems?.find(p => p.Id === id);
  async function look(id) {
    if (looking.has(id)) return; looking.add(id); paint();
    // Every indexer is asked, which can take minutes. The server answers after a while that it is still busy, and is asked again
    try { let said, n = 0; do said = await write('POST', `Reports/${id}/Check`); while (said?.Result === 'Working' && ++n < 8); await load(); }
    catch (e) { toast({ 422: T.notKnown, 502: T.noAnswer }[e?.status] || T.failed); } finally { looking.delete(id); paint(); }
  }
  function openReplace(t) {
    const goes = [t.Type === 'Season' && T.goesSeason(t.Episodes, t.Size ? room(t.Size) : ''), t.Twin?.length && T.goesTwin(t.Twin), t.ByHand ? T.mayReturn : t.PartlyByHand && T.partlyByHand].filter(Boolean);
    const dlg = openDialog(small(T.replaceTitle(esc(t.Name)), goes.map(w => sign(w)).join('') + `<p>${(t.ByHand ? T.replaceTextByHand : T.replaceText)(appOf(t))}</p><div class="lastcall-found" role="status"></div>`,
      button('button-submit lastcall-do', T.replace) + button('lastcall-plain lastcall-shut', T.cancel, 'autofocus')), SMALL, e => {
      const b = e.target.closest('.lastcall-do'); if (!b) return; let moved = false;
      change(b, () => write('POST', `Reports/${t.Id}/Replace`).catch(x => { moved = x?.status === 409; throw x; }), { 502: T.notDeleted, 422: T.notKnown, 409: T.changed }).then(ok => {
        if (ok || moved) shut?.();
        if (ok) toast(T.replacedNow(t.Name, appOf(t))); else if (moved) load().then(redraw).catch(() => {});
      });
    }, true);
    const tell = () => { const now = problem(t.Id), box = dlg.querySelector('.lastcall-found'); if (now && dlg.isConnected) box.innerHTML = poor(now) ? sign(poor(now)) : `<p>${found(now)}</p>`; };
    if (!t.Others) look(t.Id).then(tell);
    tell();
  }

  // ---------- the window: open votes, what is leaving, and the admin's own list ----------
  function listRow(t, middle, end, cls = '', foot = '') {
    const img = picture(t, 200), name = esc(t.Name);
    // While a copy is being replaced its page is gone from Jellyfin, so then there is nothing to link to
    const tag = t.Gone ? 'span' : 'a', to = t.Gone ? '' : ` href="${linkTo(t)}"`;
    return `<div class="listItem listItem-border lastcall-item ${cls}" data-id="${esc(t.Id)}" data-name="${name}">
      <${tag} class="lastcall-poster${img ? '' : ' defaultCardBackground defaultCardBackground3'}"${to} tabindex="-1" aria-hidden="true"${img ? ` style="background-image:url('${esc(img)}')"` : ''}>${img ? '' : icon(t.Type === 'Movie' ? 'movie' : 'tv')}</${tag}>
      <div class="listItemBody"><${tag} class="listItemBodyText lastcall-name"${to}>${name}</${tag}><div class="listItemBodyText secondary">${middle}</div>${foot}</div>
      <div class="lastcall-end">${end}</div></div>`;
  }
  // One reported copy. Everyone sees what is wrong and where it stands. Only the admin gets the count, the notes, the file and the buttons, and only from the server
  function problemRow(t, admin) {
    const what = `<strong>${why(t.Reason, t.Type)}</strong>`, open = t.Stage === 'Open', none = t.Stage === 'NotFound';
    if (!admin) return listRow(t, `${what}<div>${open ? T.rowOpen : T.rowReplacing}</div>`, open && t.CanJoin ? same(t, t.Name) : '', 'lastcall-problem');
    const act = (kind, cls, word) => `<button is="emby-button" type="button" class="raised emby-button ${cls} lastcall-fix" data-do="${kind}" aria-label="${word} · ${esc(t.Name)}">${word}</button>`, plain = (kind, word) => act(kind, 'lastcall-plain', word);
    const file = t.Release ? `<div class="lastcall-file"><div class="lastcall-release">${esc(t.Release).replace(/[._-](?=.)/g, '$&<wbr>')}</div>${[t.Quality && esc(t.Quality), t.Type === 'Season' && T.episodes(t.Episodes), t.Size && room(t.Size), T.copies(t.Downloads)].filter(Boolean).join(' · ')}</div>` : '';
    const line = (sign, word) => `<div class="lastcall-say">${icon(sign)}<span>${word}</span></div>`;
    // Only a file that Radarr or Sonarr has under this title's number can be replaced. Without that, the report can still be closed
    const known = !!t.Release && !t.Unknown, app = appOf(t);
    const middle = `<div class="lastcall-about">${[what, T.reports(t.Count)].join(' · ')}</div>${(t.Notes || []).map(n => `<div class="lastcall-quote">“${esc(n)}”</div>`).join('')}`
      + (open ? file + (known ? '' : line(t.Unknown ? 'warning' : 'schedule', t.Unknown ? T.unknown(app) : T.notYet(app))) + (t.ByHand ? line('warning', T.byHand) : t.PartlyByHand ? line('warning', T.partlyByHand) : '') + (t.Again ? line('warning', T.again) : '')
        : line(none ? 'warning' : 'autorenew', none ? T.notFound : T.waiting(T.since(t.Hours || 0), !t.ByHand)) + (t.Type === 'Season' && t.Missing ? line('schedule', T.missing(t.Missing, t.Episodes)) : '') + (t.Stuck ? line('warning', T.stuck(t.Stuck)) : ''));
    // All the buttons are in one line under the text, so a long file name has the full width. The answer of a check takes the place of its button, and nothing moves
    const others = !open || !known ? '' : `<span class="lastcall-others" role="status">${found(t) ? `<span>${found(t)}</span>` : plain('Check', T.check)}</span>`;
    const buttons = open ? (known ? act('Replace', 'button-submit', T.replace) : '') + plain('Fixed', T.fixed) + plain('Decline', T.decline) : none ? act('Search', 'button-submit', T.searchAgain) + plain('Close', T.closeReport) : '';
    return listRow(t, middle, '', 'lastcall-problem', buttons && `<div class="lastcall-foot"><span class="lastcall-buttons">${buttons}</span>${others}</div>`);
  }
  const waits = t => t.Stage !== 'Replacing';                       // what needs the admin: a new report, or a search that found nothing
  // ---- tabs, and a filter in each
  const TABS = ['reports', 'votes', 'leaving', 'kept'];
  let tab = 'votes', filter = {}, book = null;                      // book: the history, only for the admin and only once Closed is opened
  const START = { reports: 'open', votes: 'open' };                 // All is first in the row, and where something can wait, the tab starts on that
  const shownTabs = () => TABS.filter(t => t === 'kept' ? state.Admin : t !== 'reports' || state.Reports || state.Problems?.length || news('reports').length);
  // What came of this person's own asks, votes and reports. A dot says that there is one they haven't seen
  const news = t => (state.Decided || []).filter(d => !!d.Report === (t === 'reports')), fresh = t => (t === 'reports' || t === 'votes') && news(t).some(d => d.New);
  const dot = `<span class="lastcall-dot" role="img" aria-label="${T.fresh}" title="${T.fresh}"></span>`;
  function seen() {
    if (!['closed', 'all'].includes(filter[tab] || START[tab]) || !fresh(tab)) return;
    for (const d of news(tab)) if (d.New) { d.New = false; d.Fresh = true; }      // the tab's dot goes, and the row keeps its own until the window is opened again
    write('POST', 'Me/Seen', { Tab: tab }).catch(() => {});
  }
  // It opens where something waits for this person. A copy nobody can watch comes first
  function firstTab() {
    const { Admin: admin, Leaving: leaving, Problems: problems = [], Decided: decided = [] } = state;
    if (admin && problems.some(waits)) return ['reports'];
    if (admin ? state.Votes.some(v => !v.Favorite) : unanswered(state).length) return ['votes'];
    const first = decided.find(d => d.New) || (!leaving.length && decided[0]);
    if (first) return [first.Report ? 'reports' : 'votes', 'closed'];      // nothing waits, but there is news
    return [leaving.length ? 'leaving' : 'votes'];
  }
  // One tab: what it holds for each filter. In All, what waits comes first and what is closed last
  function sets(t) {
    const { Admin: admin, Votes: open, Leaving: leaving, Kept: kept = [], Problems: problems = [] } = state;
    const past = names => admin ? (book || []).filter(l => names.includes(l.What)) : news(t);
    const inOrder = all => admin ? [...all].sort((a, b) => a.Favorite - b.Favorite || (b.Remove - b.Keep) - (a.Remove - a.Keep)) : all;
    const withAll = parts => ({ all: Object.values(parts).flat(), ...parts });
    return {
      reports: () => withAll({ open: problems.filter(waits).sort((a, b) => (b.Stage === 'NotFound') - (a.Stage === 'NotFound')), busy: problems.filter(p => !waits(p)), closed: past(['Replaced', 'Fixed', 'ReportDeclined', 'ReportClosed']) }),
      votes: () => withAll({ open: inOrder(open), closed: past(['Approved', 'Declined', 'Undone']) }),
      leaving: () => ({ all: leaving, ...(admin ? { wanted: leaving.filter(l => l.Wishes) } : { unfinished: leaving.filter(l => l.Unfinished) }) }),
      kept: () => ({ all: kept })
    }[t]();
  }
  function tabsHtml() {
    const { Admin: admin, Votes: open, Leaving: leaving, Kept: kept = [], Problems: problems = [] } = state;
    const count = { reports: problems.filter(waits).length, votes: admin ? open.filter(v => !v.Favorite).length : unanswered(state).length, leaving: leaving.length, kept: kept.length };
    const calls = t => count[t] && (t === 'votes' || (t === 'reports' && admin));      // filled: it waits for this person. Plain: only how many there are
    return shownTabs().map(t => `<button type="button" role="tab" class="lastcall-tab" id="lastcall-tab-${t}" data-tab="${t}" aria-selected="${t === tab}" aria-controls="lastcall-panel"${t === tab ? '' : ' tabindex="-1"'}>${T.shortTabs[t] ? `<span class="lastcall-wide">${T.tabs[t]}</span><span class="lastcall-short">${T.shortTabs[t]}</span>` : `<span>${T.tabs[t]}</span>`}${count[t] ? `<span class="${calls(t) ? 'lastcall-badge' : 'lastcall-number'}">${count[t]}</span>` : ''}${fresh(t) ? dot : ''}</button>`).join('');
  }
  const MOST = 200;                                                 // rows in one list. The history can hold a thousand
  function windowHtml() {
    const { Admin: admin } = state, all = sets(tab), now = all[filter[tab]] ? filter[tab] : START[tab] || 'all', items = all[now], names = Object.keys(all);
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
    // what the admin closed has no picture, because many of these titles are gone. A user sees only what came of their own
    const past = l => `<div class="listItem listItem-border lastcall-item lastcall-past"><div class="listItemBody"><div class="listItemBodyText lastcall-name">${esc(l.Name)}${l.Year ? ` (${esc(l.Year)})` : ''}</div><div class="listItemBodyText secondary">${[l.Reason && `<strong>${why(l.Reason, l.Type)}</strong>`, T.closedAs[l.What]].filter(Boolean).join(' · ')}</div></div><div class="lastcall-end secondaryText">${day(l.At)}</div></div>`;
    const mine = d => listRow(d, d.Report ? T.endedRow[d.Verdict] ?? '' : T.outcome[d.Verdict]?.(hasDays(d) ? d.Days : null) ?? '', d.Fresh ? dot : '');
    const over = new Set(all.closed), closed = admin ? past : mine, html = {
      reports: p => problemRow(p, admin),
      votes: v => listRow(v, about(v) + (v.Favorite ? T.favorite : T.tally(v.Remove, v.Keep)) + size(v) + (v.Favorite ? '' : bar(v)), v.Favorite ? '' : admin ? decide(v.Name) : votes(v, v.Id, v.Name)),
      leaving: t => listRow(t, lines(t), (hasDays(t) ? `<span class="lastcall-left">${T.left(t.Days)}</span>` : '') + (admin ? settle(t) : t.CanWish ? wish(t, t.Id, t.Name) : '')),
      kept: t => listRow(t, esc(t.Year), `<span class="lastcall-buttons">${act('Stop', T.stop, t.Name)}</span>`)
    }[tab];
    const none = now === 'all' && over.size === 0 && admin && !book && all.closed ? T.none.loading : now === 'closed' ? admin ? book ? T.none.closed : T.none.loading : T.none.closedMine : T.none[now] || { reports: T.noReports + (admin ? '' : ' ' + T.howReport), votes: T.noVotes, leaving: T.noLeaving, kept: T.none.kept }[tab];
    const filters = names.length < 2 ? '' : `<div class="lastcall-filters" role="group" aria-label="${T.show}">${names.map(n => `<button type="button" class="lastcall-filter" data-filter="${n}" aria-pressed="${n === now}">${T.filters[n]}${n !== 'closed' && n !== 'all' && all[n].length ? ` <span>${all[n].length}</span>` : ''}${(n === 'closed' || n === 'all') && fresh(tab) ? dot : ''}</button>`).join('')}</div>`;
    const more = tab === 'votes' ? choice : tab === 'leaving' && admin ? `<span class="lastcall-total secondaryText">${total()}</span>` : '';
    return `${filters || more ? `<div class="lastcall-head">${filters}${more}</div>` : ''}${items.length ? `<div class="paperList">${items.slice(0, MOST).map(i => (over.has(i) ? closed : html)(i)).join('')}</div>${items.length > MOST ? `<p class="secondaryText lastcall-none">${T.older}</p>` : ''}` : `<p class="secondaryText lastcall-none">${none}</p>`}`;
  }
  // The admin's closed ones come from the history that the plugin keeps anyway
  async function learn() { if (!state?.Admin) return; book = await read('History').then(h => h.Lines, () => book || []); paint(); }
  const showsClosed = () => ['closed', 'all'].includes(filter[tab] || START[tab]) && !!sets(tab).closed;
  function turn(to, sub) {
    if (to) tab = to; if (sub) filter[tab] = sub;
    seen(); paint(); const inner = document.querySelector('.lastcall-large .formDialogContent'); if (inner) inner.scrollTop = 0;
    if (showsClosed()) learn();
    if ([...state.Votes, ...state.Leaving].some(t => !sizes[t.Id])) weigh();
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
  async function openWindow(to) {
    try { await load(); } catch { return toast(T.failed); }
    const [first, sub] = shownTabs().includes(to) ? [to] : firstTab(); tab = first; filter = sub ? { [first]: sub } : {}; book = null; seen();
    const dlg = openDialog(`<div class="formDialogHeader formDialogHeader-clear"><button is="paper-icon-button-light" type="button" class="paper-icon-button-light lastcall-shut" autofocus title="${T.close}" aria-label="${T.close}">${icon('arrow_back')}</button><h3 class="formDialogHeaderTitle">${T.name}</h3></div>
      <div class="lastcall-tabs" role="tablist" aria-label="${T.name}">${tabsHtml()}</div>
      <div class="formDialogContent smoothScrollY"><div class="dialogContentInner dialog-content-centered lastcall-window" id="lastcall-panel" role="tabpanel" aria-labelledby="lastcall-tab-${tab}">${windowHtml()}</div></div>`, 'dialog-fixedSize dialog-small lastcall-large', async e => {
      const other = e.target.closest('.lastcall-tab'), sub = e.target.closest('.lastcall-filter'); if (other) return turn(other.dataset.tab); if (sub) return turn(null, sub.dataset.filter);
      const fix = e.target.closest('.lastcall-fix'); if (fix) return onFix(fix);
      const b = e.target.closest('.lastcall-decide, .lastcall-act'); if (!b) return onVote(e);
      const line = b.closest('.lastcall-item'), { id, name } = line.dataset, what = b.dataset.do;
      if (what !== 'LetGo') line.classList.add('lastcall-gone');
      if (!await change(b, () => write('POST', `${{ Approve: 'Votes', Decline: 'Votes', Stop: 'Kept' }[what] || 'Leaving'}/${id}/${what}`))) return line.classList.remove('lastcall-gone');
      const now = state.Leaving.find(t => t.Id === id);
      toast({ Approve: () => T.approved(name, now?.Days, now && isShow(now)), Decline: () => T.declined(name), Undo: () => T.undone(name), Keep: () => T.keptNow(name), LetGo: () => T.wentOn(name), Stop: () => T.stopped(name) }[what]());
    });
    weigh(); if (showsClosed()) learn();
    // Radarr or Sonarr may still be looking up which file it is. One more look gets the answer
    if (state.Admin && state.Problems?.some(p => p.Stage === 'Open' && !p.Release && !p.Unknown)) setTimeout(() => { if (dlg.isConnected) load().then(paint, () => {}); }, 4000);
    // the arrow keys go from tab to tab, as in any row of tabs
    dlg.addEventListener('keydown', e => {
      if (!e.target.closest?.('.lastcall-tab') || !['ArrowLeft', 'ArrowRight', 'Home', 'End'].includes(e.key)) return;
      e.preventDefault(); const all = shownTabs(), at = all.indexOf(tab), step = (e.key === 'ArrowRight') === (getComputedStyle(dlg).direction !== 'rtl') ? 1 : -1;
      turn(e.key === 'Home' ? all[0] : e.key === 'End' ? all.at(-1) : all[(at + step + all.length) % all.length]); dlg.querySelector('.lastcall-tab[aria-selected="true"]').focus();
    });
    dlg.addEventListener('change', async e => {
      const box = e.target.closest('.lastcall-home'); if (!box) return;
      const on = box.checked; box.disabled = true;
      try { await write('POST', 'Me', { Row: on }); await load(); await redraw(); dlg.querySelector('.lastcall-home').focus({ preventScroll: true }); toast(on ? T.nowHome : T.nowIcon); }
      catch { box.disabled = false; box.checked = !on; toast(T.failed); }
    });
  }

  // the admin's buttons on a reported copy
  async function onFix(b) {
    const line = b.closest('.lastcall-item'), id = line.dataset.id, what = b.dataset.do, t = problem(id); if (!t) return;
    if (what === 'Check') return look(id);
    if (what === 'Replace') return openReplace(t);
    if (what !== 'Search') line.classList.add('lastcall-gone');
    if (!await change(b, () => write('POST', `Reports/${id}/${what}`), { 422: T.notKnown })) return line.classList.remove('lastcall-gone');
    toast({ Fixed: () => T.fixedNow(t.Name), Decline: () => T.declinedReport(t.Name), Search: () => T.searching(appOf(t)), Close: () => T.closed }[what]());
  }

  // ---------- one way to change something, and one way to show it everywhere ----------
  async function change(b, send, words = { 502: T.notTaken, 422: T.noList, 429: T.fullShort }) {
    const all = [...(b.closest('.lastcall-buttons, .formDialogFooter') || b.parentElement).querySelectorAll('button')];
    for (const x of all) x.disabled = true;                          // no double votes on a double tap
    try { await send(); await load(); await redraw(); return true; } catch (e) { toast(words[e?.status] || T.failed); return false; } finally { for (const x of all) x.disabled = false; }
  }
  // Pressing your own vote again takes it back.
  function onVote(e) {
    const b = e.target.closest('.lastcall-vote'); if (!b) return Promise.resolve(false);
    if (b.classList.contains('lastcall-same')) { const mine = b.getAttribute('aria-pressed') === 'true'; return change(b, () => join(b.closest('[data-id]').dataset.id, mine), { 429: T.reportsFullShort }).then(ok => { if (ok) toast(mine ? T.unreported : T.joined); return ok; }); }
    return change(b, () => say(b.closest('[data-id]').dataset.id, b.dataset.vote, b.getAttribute('aria-pressed') === 'true'));
  }
  // what is "remove" or "keep" for a vote, and nothing for "Keep it" on a title that is leaving
  const say = (id, what, back) => what ? back ? write('DELETE', `Votes/${id}`) : write('POST', `Votes/${id}`, { Vote: what }) : write(back ? 'DELETE' : 'POST', `Leaving/${id}/Wish`);
  const join = (id, back) => write(back ? 'DELETE' : 'POST', `Reports/${id}` + (back ? '' : '/Join'));
  function paint() {
    const open = document.querySelector('.lastcall-window'); if (!open) return;
    const tabs = document.querySelector('.lastcall-tabs'), now = open.contains(document.activeElement) || tabs.contains(document.activeElement) ? document.activeElement : null;
    const row = now?.closest('.lastcall-item'), what = now?.dataset.vote, sub = now?.dataset.filter, onTab = now?.dataset.tab;
    tabs.innerHTML = tabsHtml(); open.innerHTML = windowHtml(); open.setAttribute('aria-labelledby', 'lastcall-tab-' + tab);
    const to = onTab ? tabs.querySelector('[aria-selected="true"]') : sub ? open.querySelector(`[data-filter="${sub}"]`)
      : row && [...open.querySelectorAll('.lastcall-item')].find(r => r.dataset.id === row.dataset.id)?.querySelector(what ? `[data-vote="${what}"]` : 'button');
    (to || (now && !now.isConnected && tabs.querySelector('[aria-selected="true"]')))?.focus({ preventScroll: true });
  }
  async function redraw() {
    if (document.querySelector('.lastcall-window')) { paint(); if (book) learn(); if ([...state.Votes, ...state.Leaving].some(t => !sizes[t.Id])) weigh(); }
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
    const n = !state ? 0 : state.Admin ? state.Votes.filter(v => !v.Favorite).length + (state.Problems || []).filter(waits).length : unanswered(state).length;
    let b = document.querySelector('.lastcall-door'); const news = !!state?.Decided?.length && !state.Leaving.length && !unanswered(state).length;   // with no row to open the window from, there would be no way to see what came of an ask
    wanted = !!state && signedIn() && !tv() && (!state.Row || (state.Admin && n > 0) || news); if (!wanted) return b?.remove();
    const bar = topBar();
    if (!b) {
      if (!bar) return;
      const hold = document.createElement('div');
      hold.innerHTML = `<button is="paper-icon-button-light" type="button" class="paper-icon-button-light headerButton headerButtonRight lastcall-door"><span class="material-icons lastcall-icon" aria-hidden="true">${BALLOT}</span><span class="lastcall-count"></span></button>`;
      b = hold.firstElementChild; b.addEventListener('click', () => openWindow());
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
    pressed.push({ id, until: Date.now() + 8000, got: about(id) });
  };
  // The menu opens a moment after the press, and the answer has to be there by then. So it is asked for when a mouse rests on a title, or at the latest when the button goes down.
  // That is only reading ahead. Whose menu it is, is still decided by the press.
  const HAS = ['Movie', 'Series', 'Season', 'Episode'], REST = 120;    // what Last Call can have entries for, and how long a mouse has to stay
  let resting = { id: null, timer: 0, at: 0 };
  function rest(e) {
    if (e.pointerType !== 'mouse') return;
    const on = e.target.closest?.('[data-id][data-serverid]'), more = !on && e.target.closest?.('#itemDetailPage:not(.hide) .btnMoreCommands');
    const id = on ? HAS.includes(on.dataset.type) ? on.dataset.id : null : more ? pageId() : null;
    if (id !== resting.id) { clearTimeout(resting.timer); resting = { id, timer: 0, at: 0 }; }
    if (!id || resting.timer || Date.now() - resting.at < GOOD || !state || tv() || !signedIn()) return;
    const now = resting; now.timer = setTimeout(() => { now.timer = 0; now.at = Date.now(); if (signedIn()) about(id); }, REST);
  }
  for (const what of ['pointerover', 'pointermove']) document.addEventListener(what, rest, { capture: true, passive: true });
  document.addEventListener('pointerdown', e => {
    if (tv() || !signedIn()) return;
    const dots = e.target.closest?.('[data-action="menu"]'), more = e.target.closest?.('#itemDetailPage:not(.hide) .btnMoreCommands');
    const id = e.button === 2 || (e.button === 0 && e.ctrlKey) ? e.target.closest?.('[data-id][data-serverid]')?.dataset.id : e.button ? null : dots ? dots.closest('[data-id]')?.dataset.id : more ? pageId() : null;   // Ctrl and a click is the right click of a Mac
    if (id) about(id);
  }, true);
  document.addEventListener('contextmenu', e => press(e.target.closest?.('[data-id][data-serverid]')?.dataset.id), true);
  document.addEventListener('command', e => { if (e.detail?.command === 'menu') press(e.target.closest?.('[data-id]')?.dataset.id); }, true);
  document.addEventListener('click', e => {
    const dots = e.target.closest?.('[data-action="menu"]'), more = e.target.closest?.('#itemDetailPage:not(.hide) .btnMoreCommands');
    if (dots) press(dots.closest('[data-id]')?.dataset.id); else if (more) press(pageId()); else {
      pressed = []; forget();                                        // a press on anything else opens something else, and may change what the menu offers: watched, a favorite
      if (e.target.closest?.('[data-serverid], .mainDetailButtons')) setTimeout(forget, 700);   // Jellyfin needs a moment to save that
    }
  }, true);

  function onMenu(box) {
    const sheet = box.querySelector('.actionSheet'), list = sheet?.querySelector('.actionSheetScroller'); if (!list || !pressed.length) return;
    if (!MENU.some(k => list.querySelector(`.actionSheetMenuItem[data-id="${k}"]`))) return;
    const now = pressed.filter(p => p.until > Date.now()), ids = new Set(now.map(p => p.id)); pressed = [];
    if (ids.size !== 1) return;
    const { id, got } = now.at(-1);
    const add = (p, late) => {
      if (known.get(id) !== p) p = about(id);                         // something has changed since the press
      if (p.item) return addSection(sheet, list, id, p.item, late);
      p.answer.then(() => { if (p.item && sheet.isConnected && !sheet.classList.contains('hide')) add(p, true); }).catch(() => {});
    };
    add(got, false);
  }
  function menuOf(id, item) {
    const show = isShow(item), send = (what, back, word) => async () => { try { await say(id, what, back); await load(); await redraw(); toast(word); } catch { toast(T.failed); } };
    // A vote is about a movie or a whole show, a report about a movie, a season or an episode. Each part says itself where it belongs
    return [...votesOf(id, item, show, send), ...reportOf(id, item)];
  }
  function reportOf(id, item) {
    const r = item.Report;
    if (r?.CanJoin) return [['flag', T.sameMenu, r.Mine, async () => { try { await join(r.Id, r.Mine); await load(); await redraw(); toast(r.Mine ? T.unreported : T.joined); } catch (e) { toast(e?.status === 429 ? T.reportsFullShort : T.failed); } }]];
    return item.CanReport ? [['flag', T.report, false, () => openReport(id, item)]] : [];
  }
  function votesOf(id, item, show, send) {
    if (!show && item.Type !== 'Movie') return [];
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
