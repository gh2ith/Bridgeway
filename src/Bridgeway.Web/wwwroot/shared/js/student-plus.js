// Student Plus: the student's match summary in Opportunities, and the window that explains and sells the membership.
// Hidden scores never reach the browser, so nothing here can hint at them.
(() => {
    'use strict';
    const $ = id => document.getElementById(id);
    const dialog = $('plusPlans');
    const price = dialog.dataset.price + ' JOD';
    const days = dialog.dataset.days;
    const views = ['plusOffer', 'plusPay', 'plusDone'];
    let step = 0; // Changes with every view, so a late PayPal reply cannot draw over a newer one.
    let state = null; // Set on the student dashboard only.

    function el(tag, cls, ...children) {
        const node = document.createElement(tag);
        if (cls) node.className = cls;
        node.append(...children.filter(child => child != null));
        return node;
    }
    function button(label, cls, run) {
        const node = el('button', cls, label);
        node.type = 'button';
        node.addEventListener('click', run);
        return node;
    }
    const plural = (count, word) => count + ' ' + word + (count === 1 ? '' : 's');
    const day = value => new Date(value).toLocaleDateString('en-GB', { day: 'numeric', month: 'long', year: 'numeric' });

    function show(view) {
        step++;
        views.forEach(id => { if ($(id)) $(id).hidden = id !== view; });
        dialog.setAttribute('aria-labelledby', { plusOffer: 'plusTitle', plusPay: 'plusPayTitle', plusDone: 'plusDoneTitle' }[view]);
        dialog.scrollTop = 0;
        return step;
    }
    function open() {
        if (dialog.open) return;
        if (state) describeOffer();
        show('plusOffer');
        dialog.showModal();
        $('plusTitle').focus({ preventScroll: true });
    }

    document.addEventListener('click', event => {
        if (event.target.closest('[aria-controls="plusPlans"]')) open();
        else if (event.target.closest('[data-plus-close]') || event.target === dialog) dialog.close();
    });
    window.addEventListener('popstate', () => dialog.close());
    if (!$('plusBuy')) return; // The homepage explains the plans; payment needs a signed-in student.

    // One square per internship that has a score: filled when this plan shows it.
    const MAX_CELLS = 40;
    function cells(node, visible, total) {
        node.hidden = total < 2 || total > MAX_CELLS;
        node.replaceChildren(...(node.hidden ? [] : Array.from({ length: total }, (_, index) => el('i', index < visible ? 'is-on' : ''))));
    }
    function summarize(roles) {
        const scored = roles.filter(role => Number.isInteger(role.matchPercent));
        const hidden = roles.filter(role => role.matchLocked).length;
        return { roles, scored, hidden, total: scored.length + hidden, member: roles.some(role => role.missingSkills) };
    }
    const isMember = () => Boolean(state.setup ? state.setup.plus.expiresAt : window.BridgewayApi.user()?.plusUntil) || state.member;
    const offer = () => state.setup?.clientId ? state.setup.offers.find(item => item.courseId === state.setup.plus.id) : null;

    function describeOffer() {
        const { scored, hidden, total } = state;
        $('plusFreeScores').textContent = hidden ? scored.length + ' of your ' + total + ' match scores' : 'Your top 3 match scores';
        $('plusAllScores').textContent = hidden ? 'All ' + total + ' of your match scores' : 'Your match score for every internship';
        cells($('plusFreeCells'), scored.length, hidden ? total : 0);
        cells($('plusAllCells'), total, hidden ? total : 0);
        const ready = total > 0;
        const payable = Boolean(offer());
        $('plusBuy').disabled = !payable || isMember();
        $('plusOfferNote').textContent = isMember() ? 'You already have Student Plus.'
            : !payable ? 'Payment isn’t available right now. Everything on Free still works.'
            : 'Pay once. It ends after ' + days + ' days and never renews by itself.' + (ready ? '' : ' Your scores appear once you add a CV or skills.');
    }

    async function loadSetup() {
        const setup = await window.BridgewayApi.get('/api/course-checkout').catch(() => null);
        if (!state) return;
        state.setup = setup;
        if (setup) window.BridgewayStudentChrome.setPlus(setup.plus.expiresAt);
        paint();
        if (dialog.open && !$('plusOffer').hidden) describeOffer();
    }

    function pay(notice) {
        const current = offer();
        if (!current) return describeOffer();
        const view = show('plusPay');
        const amount = window.BridgewayCheckout.money(current.amount, state.setup.currency);
        $('plusCharge').textContent = amount;
        $('plusPayButtons').replaceChildren();
        if (!notice) $('plusPayTitle').focus({ preventScroll: true });
        window.BridgewayCheckout.pay({
            setup: state.setup, id: state.setup.plus.id, amount: current.amount, notice, mount: $('plusPayButtons'),
            terms: 'PayPal charges in US dollars. This is a single payment.',
            pendingText: 'PayPal is still processing this payment. Plus starts when it clears.',
            say: (text, failed) => {
                if (step !== view) return;
                $('plusPayStatus').textContent = text;
                $('plusPayStatus').classList.toggle('is-failed', Boolean(failed));
            },
            isOpen: () => dialog.open && step === view,
            isCurrent: () => dialog.open && step === view,
            onPaid: paid,
            restart: pay
        });
    }
    async function paid(result) {
        const visible = dialog.open;
        document.querySelector('dialog[open]:has(.opportunity-details)')?.close();
        window.dispatchEvent(new Event('bridgeway:matching-changed'));
        if (visible) {
            show('plusDone');
            $('plusReceipt').hidden = !result.orderId;
            if (result.orderId) {
                $('plusPaid').textContent = window.BridgewayCheckout.money(result.amount, state.setup.currency);
                $('plusOrder').textContent = result.orderId.slice(0, 8).toUpperCase();
            }
            describeDone();
            $('plusDoneTitle').focus({ preventScroll: true });
        }
        await loadSetup();
        describeDone();
    }
    function describeDone() {
        const until = state.setup?.plus.expiresAt;
        const ready = state.total > 0;
        $('plusDoneText').textContent = (until ? 'You have Plus until ' + day(until) + '. ' : '')
            + (ready ? 'Every match score is now visible in Opportunities.' : 'Add your CV or skills to get a match score for every internship.');
        $('plusAddCv').hidden = $('plusLater').hidden = ready;
        $('plusSeeScores').hidden = !ready;
    }
    $('plusBuy').addEventListener('click', () => pay());
    $('plusBack').addEventListener('click', () => {
        show('plusOffer');
        $('plusBuy').focus({ preventScroll: true });
    });
    dialog.addEventListener('close', () => {
        step++;
        $('plusPayButtons').replaceChildren();
        // The control that opened this window is redrawn after a purchase, so return to the summary instead.
        if (!$('plusDone').hidden) $('matchPanelTitle')?.focus({ preventScroll: true });
    });

    // The match summary at the top of Opportunities.
    function plusLink(label, cls = 'match-link') {
        const node = button(label, cls, () => {}); // The document listener opens the window.
        node.setAttribute('aria-haspopup', 'dialog');
        node.setAttribute('aria-controls', 'plusPlans');
        return node;
    }
    function heading(text) {
        const node = el('h2', '', text);
        node.id = 'matchPanelTitle';
        node.tabIndex = -1;
        return node;
    }
    function cvLink(label, cls) {
        const node = el('a', cls, label);
        node.href = '/Student/Profile#student-cv';
        return node;
    }
    function topMatches() {
        const top = state.scored.filter(role => role.matchPercent > 0).sort((a, b) => b.matchPercent - a.matchPercent || a.title.localeCompare(b.title)).slice(0, 3);
        if (!top.length) return el('p', 'match-none', 'None of these internships match your CV or saved skills yet. Adding more skills may change that.');
        return el('ol', 'match-list', ...top.map(role => {
            const meter = el('span', 'match-meter', el('span'));
            meter.setAttribute('aria-hidden', 'true');
            meter.firstChild.style.width = role.matchPercent + '%';
            const row = button('', 'match-row', () => state.openRole(role));
            row.append(el('span', 'match-percent', role.matchPercent + '%'),
                el('span', 'match-role', el('strong', '', role.title), el('span', '', role.companyName)), meter);
            row.setAttribute('aria-label', role.title + ' at ' + role.companyName + ', ' + role.matchPercent + '% match. View internship');
            return el('li', '', row);
        }));
    }
    function skillsToBuild() {
        const counts = new Map();
        state.roles.forEach(role => new Set(role.missingSkills || []).forEach(skill => counts.set(skill, (counts.get(skill) || 0) + 1)));
        return [...counts].sort((a, b) => b[1] - a[1] || a[0].localeCompare(b[0])).slice(0, 4);
    }
    function memberSide(until) {
        // Just paid, and the full scores have not arrived yet: claim nothing about skills.
        if (!state.member) return el('div', 'match-side', el('h3', '', 'Student Plus is on'),
            el('p', '', 'Reload the page if your new scores don’t appear.'), until);
        const skills = skillsToBuild();
        return el('div', 'match-side',
            el('h3', '', skills.length ? 'Skills to build next' : 'You have the skills they list'),
            el('p', '', skills.length ? 'Most requested by these internships, and not in your CV or profile.'
                : 'Every skill these internships list is in your CV or profile.'),
            skills.length ? el('ul', 'match-skills', ...skills.map(([skill, count]) =>
                el('li', '', el('strong', '', skill), el('span', '', plural(count, 'internship'))))) : null,
            until);
    }
    const plusTerms = () => el('p', 'match-terms', price + ' for ' + days + ' days. No renewal.');
    function plusOfferSide(title, ...benefits) {
        return el('div', 'match-side is-offer',
            el('h3', '', title),
            el('ul', 'match-benefits', ...benefits.map(text => el('li', '', text))),
            plusLink('See Student Plus', 'match-cta'), plusTerms());
    }
    function freeSide() {
        const { scored, hidden, total } = state;
        if (!total) return plusOfferSide('Go further with Student Plus',
            'A match score for every internship, not only your top 3',
            'The skills each internship asks for that you’re missing',
            'An alert when a strong new match is posted');
        if (!hidden) return plusOfferSide('Get more from your matches with Student Plus',
            'The skills each internship asks for that you’re missing',
            'An alert when a strong new match is posted');
        const strip = el('div', 'plus-cells');
        strip.setAttribute('aria-hidden', 'true');
        cells(strip, scored.length, total);
        return el('div', 'match-side is-offer', strip,
            el('h3', '', 'You can see ' + scored.length + ' of ' + total + ' scores'),
            el('p', '', 'Student Plus shows the other ' + hidden + ', and which skills each internship asks for that you’re missing.'),
            plusLink('Show all ' + total + ' scores', 'match-cta'),
            plusTerms());
    }
    // Scores fill in once per visit. A repaint during that time continues the motion instead of restarting it.
    const FILL_TIME = 1400;
    let filledFrom = null;
    function paint() {
        const panel = $('matchPanel');
        if (!panel) return;
        filledFrom ??= performance.now();
        const elapsed = performance.now() - filledFrom;
        panel.classList.toggle('is-filling', elapsed < FILL_TIME);
        panel.style.setProperty('--filled', -Math.round(elapsed) + 'ms');
        const hadFocus = panel.contains(document.activeElement);
        const expiry = state.setup?.plus.expiresAt;
        const until = expiry ? el('p', 'match-terms', 'Student Plus is on until ' + day(expiry) + '.') : null;
        panel.hidden = !state.roles.length;
        panel.classList.toggle('is-empty', !state.total && isMember());
        if (!state.total && isMember()) panel.replaceChildren(
            el('div', 'match-main', heading('Find out which internships fit you'),
                el('p', '', 'Add your CV or skills and Bridgeway scores every internship against what it asks for.')),
            el('div', 'match-start', cvLink('Add your CV', 'match-cta'), until));
        else if (!state.total) panel.replaceChildren(
            el('div', 'match-main match-intro', heading('Find out which internships fit you'),
                el('p', '', 'Add your CV or skills and Bridgeway scores every internship against what it asks for. Your top 3 scores are free.'),
                cvLink('Add your CV', 'match-cta')),
            freeSide());
        else panel.replaceChildren(
            el('div', 'match-main',
                el('div', 'match-head', heading('Your best matches'), cvLink('Update CV', 'match-link')),
                topMatches(),
                el('p', 'match-terms', 'Estimated from your saved skills and CV. A score doesn’t predict acceptance.')),
            isMember() ? memberSide(until) : freeSide());
        if (hadFocus) $('matchPanelTitle').focus({ preventScroll: true });
    }

    window.BridgewayPlus = {
        link: plusLink,
        /* Called with each fresh catalog. openRole shows one internship. */
        update(roles, openRole) {
            const first = !state;
            state = { ...summarize(roles), openRole, setup: state?.setup ?? null };
            paint();
            if (first) loadSetup();
        }
    };
})();
