// Student course catalog and PayPal checkout. Lesson access is not connected yet.
(() => {
    'use strict';
    const root = document.getElementById('tab-courses');
    if (!root) return;
    const $ = id => document.getElementById(id);
    const grid = $('coursesGrid');
    const note = $('coursesNote');
    const compare = $('coursesCompare');
    const outlineDialog = $('courseDialog');
    const compareDialog = $('compareDialog');
    const PREVIEW_TOPICS = 3;
    let catalog = [];
    let setup = null; // Payment options and enrollments; null means they could not be loaded.

    function el(tag, cls, ...children) {
        const node = document.createElement(tag);
        if (cls) node.className = cls;
        node.append(...children.filter(child => child != null));
        return node;
    }
    function icon(name) {
        const node = el('i', 'bi bi-' + name);
        node.setAttribute('aria-hidden', 'true');
        return node;
    }
    const plural = (count, word) => count + ' ' + word + (count === 1 ? '' : 's');
    const hasPrices = () => catalog.some(course => course.price !== null);
    const priceText = course => course.price === null ? 'Price pending' : course.price === 0 ? 'Free'
        : course.price.toLocaleString('en', { minimumFractionDigits: Number.isInteger(course.price) ? 0 : 2, maximumFractionDigits: 3 }) + ' JOD';

    const isEnrolled = course => Boolean(setup?.enrolled.includes(course.id));
    const offerFor = course => setup?.clientId ? setup.offers.find(offer => offer.courseId === course.id) : undefined;
    const money = amount => amount.toLocaleString('en-US', { style: 'currency', currency: setup.currency }) + ' ' + setup.currency;

    function cover(course) {
        const template = $('cover-' + course.slug) || $('cover-default');
        const node = el('div', 'course-cover', template.content.firstElementChild.cloneNode(true));
        node.dataset.cover = template.id.slice(6);
        return node;
    }
    function outlineButton(course) {
        const button = el('button', 'course-open', 'View outline', icon('arrow-right'));
        button.type = 'button';
        button.dataset.course = course.id;
        button.setAttribute('aria-haspopup', 'dialog');
        button.setAttribute('aria-label', 'View outline: ' + course.title);
        return button;
    }
    function card(course, index) {
        const topics = el('ol', 'course-topics', ...course.topics.slice(0, PREVIEW_TOPICS).map(topic => el('li', '', topic.title)));
        topics.setAttribute('role', 'list');
        const extra = course.topics.length - PREVIEW_TOPICS;
        const node = el('article', 'course-card', cover(course), el('div', 'course-body',
            el('p', 'course-kicker', course.category),
            el('h3', '', course.title),
            el('p', 'course-summary', course.description),
            topics,
            extra > 0 ? el('p', 'course-more', plural(extra, 'more topic')) : null,
            el('div', 'course-actions',
                isEnrolled(course) ? el('span', 'course-enrolled', icon('check-circle-fill'), 'Enrolled')
                    : el('span', course.price === null ? 'course-count' : 'course-price', hasPrices() ? priceText(course) : plural(course.topics.length, 'topic')),
                outlineButton(course))));
        node.style.setProperty('--i', Math.min(index, 8));
        return node;
    }
    function placeholder() {
        const node = el('div', 'course-card is-loading', el('div', 'course-cover'),
            el('div', 'course-body', el('span'), el('span'), el('span'), el('span')));
        node.setAttribute('aria-hidden', 'true');
        return node;
    }
    function message(iconName, title, text, action) {
        return el('div', 'courses-message', icon(iconName), el('h3', '', title), el('p', '', text), action);
    }

    let request = 0;
    async function load() {
        const current = ++request;
        // A refresh keeps the cards on screen; only a first load shows placeholders.
        if (!catalog.length) {
            note.textContent = 'Loading courses…';
            compare.hidden = true;
            grid.replaceChildren(placeholder(), placeholder(), placeholder());
        }
        grid.setAttribute('aria-busy', 'true');
        try {
            const [courses, checkout] = await Promise.all([
                window.BridgewayApi.get('/api/courses'),
                window.BridgewayApi.get('/api/course-checkout').catch(() => null)
            ]);
            if (current !== request) return;
            const changed = JSON.stringify([courses, checkout]) !== JSON.stringify([catalog, setup]);
            catalog = courses;
            setup = checkout;
            compare.hidden = catalog.length < 2;
            note.textContent = !catalog.length ? 'The catalog is empty right now.'
                : catalog.some(offerFor) ? 'Explore what each course covers and enroll with PayPal or a card.'
                : hasPrices() ? 'Explore what each course covers. Enrollment is currently closed.'
                : 'Explore what each course covers. Pricing and enrollment are not yet available.';
            if (!catalog.length) grid.replaceChildren(message('journal-bookmark', 'No courses yet', 'Published courses will appear here with their full outline.'));
            else if (changed) grid.replaceChildren(...catalog.map(card));
        } catch (error) {
            if (current !== request) return;
            if (catalog.length) {
                note.textContent = 'Showing the last loaded courses. They could not be refreshed.';
                return;
            }
            const retry = el('button', 'course-open', 'Retry');
            retry.type = 'button';
            retry.addEventListener('click', async () => {
                await load();
                grid.querySelector('button')?.focus({ preventScroll: true });
            });
            note.textContent = 'The catalog is unavailable.';
            grid.replaceChildren(message('exclamation-circle', 'Courses did not load', error.message, retry));
        } finally {
            if (current === request) grid.removeAttribute('aria-busy');
        }
    }
    // Other scripts also touch this panel's classes, so load only when the tab becomes active.
    let active = false;
    function refresh() {
        const next = root.classList.contains('is-active');
        if (next && !active) load();
        active = next;
    }
    new MutationObserver(refresh).observe(root, { attributes: true, attributeFilter: ['class'] });
    document.addEventListener('DOMContentLoaded', refresh);

    // The card's cover grows into the dialog's cover where the browser supports view transitions.
    const still = matchMedia('(prefers-reduced-motion: reduce)');
    function morph(from, change, to) {
        if (!document.startViewTransition || still.matches || !from) {
            change();
            return;
        }
        from.style.viewTransitionName = 'course-cover';
        let target = null;
        const transition = document.startViewTransition(() => {
            from.style.viewTransitionName = '';
            change();
            target = to();
            if (target) target.style.viewTransitionName = 'course-cover';
        });
        transition.ready.catch(() => {});
        transition.finished.catch(() => {}).finally(() => {
            from.style.viewTransitionName = '';
            if (target) target.style.viewTransitionName = '';
        });
    }

    // Payment. The server sets the amount, takes the payment and records the enrollment; this only opens PayPal.
    let sdk = null;
    function loadPayPal() {
        sdk ??= new Promise((resolve, reject) => {
            const script = document.createElement('script');
            script.src = 'https://www.paypal.com/sdk/js?' + new URLSearchParams({
                'client-id': setup.clientId, currency: setup.currency, intent: 'capture', components: 'buttons',
                'disable-funding': 'credit,paylater,venmo' // Leaves PayPal and the debit or credit card form.
            });
            script.addEventListener('load', () => window.paypal?.Buttons ? resolve(window.paypal) : reject(new Error('PayPal did not load.')));
            script.addEventListener('error', () => { script.remove(); reject(new Error('PayPal did not load.')); });
            document.head.append(script);
        }).catch(error => { sdk = null; throw error; });
        return sdk;
    }
    const showing = course => outlineDialog.open && outlineDialog.dataset.course === course.id;
    function say(course, text) { if (showing(course)) $('courseStatus').textContent = text; }
    function payAction(course, label, action) {
        if (!showing(course)) return;
        const button = el('button', '', label);
        button.type = 'button';
        button.addEventListener('click', action);
        $('coursePay').replaceChildren(button);
    }
    function settled(course, step) {
        if (step.state === 'enrolled') {
            if (!isEnrolled(course)) setup.enrolled.push(course.id);
            grid.replaceChildren(...catalog.map(card));
            opener = grid.querySelector('[data-course="' + course.id + '"]');
            if (showing(course)) {
                if (step.orderId) showSuccess(course, step);
                else {
                    showOutlineView(course);
                    $('courseTitle').focus({ preventScroll: true });
                }
            }
            return;
        }
        say(course, 'PayPal is still processing this payment. You will be enrolled when it clears.');
        payAction(course, 'Check payment', async () => {
            say(course, 'Checking the payment…');
            try { settled(course, await window.BridgewayApi.post('/api/course-checkout/' + step.orderId + '/capture')); }
            catch (error) { say(course, error.message); }
        });
    }
    let paymentView = 0;
    const termsFor = offer => 'You pay ' + money(offer.amount) + ' through PayPal. One-time payment.';
    function setView(name, offer) {
        const outline = name === 'outline';
        paymentView++;
        outlineDialog.scrollTop = 0;
        $('coursePay').replaceChildren();
        $('courseOutline').hidden = !outline;
        $('coursePayment').hidden = name !== 'payment';
        $('courseSuccess').hidden = name !== 'success';
        $('courseToOutline').hidden = name !== 'payment';
        $('courseEnroll').hidden = !outline || !offer;
        $('courseBack').hidden = name === 'payment' || Boolean(offer);
        outlineDialog.querySelector('.course-detail').scrollTop = 0;
        return paymentView;
    }
    function showOutlineView(course) {
        const offer = isEnrolled(course) ? undefined : offerFor(course);
        setView('outline', offer);
        $('courseStatus').textContent = isEnrolled(course) ? 'You are enrolled. Lessons are not open yet.'
            : !setup ? 'Payment options did not load. Reload the page to try again.'
            : offer ? termsFor(offer) : 'Enrollment is closed';
    }
    function showSuccess(course, step) {
        setView('success');
        $('courseSuccessText').textContent = 'You are now enrolled in ' + course.title + '.';
        $('courseSuccessAmount').textContent = money(step.amount);
        $('courseSuccessOrder').textContent = step.orderId.slice(0, 8).toUpperCase();
        $('courseStatus').textContent = 'Lessons are not open yet.';
        $('courseSuccessTitle').focus({ preventScroll: true });
    }
    async function showPayment(course, notice) {
        const offer = offerFor(course);
        if (!offer) return showOutlineView(course);
        const view = setView('payment', offer);
        const pay = $('coursePay');
        const terms = termsFor(offer);
        if (!notice) {
            say(course, 'Loading PayPal…');
            $('coursePaymentTitle').focus({ preventScroll: true });
        }
        let paypal;
        try { paypal = await loadPayPal(); }
        catch {
            if (view !== paymentView) return;
            say(course, 'PayPal did not load. Check your connection.');
            payAction(course, 'Try again', () => showPayment(course));
            return;
        }
        if (view !== paymentView || !showing(course)) return;
        say(course, notice || terms);
        let orderId = null;
        let reason = null; // PayPal wraps errors, so keep the readable one.
        let early = null;
        try {
            await paypal.Buttons({
                style: { layout: 'vertical', color: 'gold', shape: 'rect', height: 46 },
                async createOrder() {
                    reason = early = null;
                    say(course, terms);
                    try {
                        const step = await window.BridgewayApi.post('/api/course-checkout', { courseId: course.id, amount: offer.amount });
                        orderId = step.orderId;
                        if (step.state === 'approve') return step.payPalOrderId;
                        early = step; // An earlier payment was found, so there is nothing new to approve.
                    } catch (error) { reason = error.message; }
                    throw new Error('checkout-stopped');
                },
                async onApprove() {
                    say(course, 'Confirming your payment…');
                    try { settled(course, await window.BridgewayApi.post('/api/course-checkout/' + orderId + '/capture')); }
                    catch (error) {
                        // A filled card form still points at the old order, so offer fresh buttons.
                        if (showing(course) && view === paymentView) showPayment(course, error.message);
                    }
                },
                onCancel() { say(course, 'Payment cancelled. You were not charged.'); },
                onError() {
                    if (early) settled(course, early);
                    else say(course, reason || 'PayPal could not finish. Try again; an earlier payment is checked first.');
                }
            }).render(pay);
        } catch {
            if (view === paymentView) say(course, 'The PayPal button did not load. Close this course and open it again.');
        }
    }

    let opener = null;
    const cardCover = id => [...grid.querySelectorAll('[data-course]')].find(button => button.dataset.course === id)
        ?.closest('.course-card').querySelector('.course-cover');
    function showOutline(course, source) {
        const stage = $('courseStage');
        const price = $('coursePrice');
        morph(source, () => {
            if (compareDialog.open) compareDialog.close();
            stage.replaceChildren(cover(course));
            $('courseKicker').textContent = course.category + ' · ' + plural(course.topics.length, 'topic');
            $('courseTitle').textContent = course.title;
            $('courseDescription').textContent = course.description;
            price.textContent = priceText(course);
            $('courseSteps').replaceChildren(...course.topics.map(topic =>
                el('li', '', el('strong', '', topic.title), topic.description ? el('p', '', topic.description) : null)));
            outlineDialog.dataset.course = course.id;
            outlineDialog.dataset.cover = stage.firstElementChild.dataset.cover;
            if (!outlineDialog.open) outlineDialog.showModal();
            outlineDialog.scrollTop = 0;
            outlineDialog.querySelector('.course-detail').scrollTop = 0;
            showOutlineView(course);
            $('courseTitle').focus({ preventScroll: true });
        }, () => stage.firstElementChild);
    }
    function closeOutline() {
        if (!outlineDialog.open) return;
        const target = cardCover(outlineDialog.dataset.course);
        morph($('courseStage').firstElementChild, () => outlineDialog.close(), () => target);
    }
    function showCompare() {
        $('compareGrid').replaceChildren(...catalog.map(course => {
            const topics = el('ol', 'course-topics', ...course.topics.map(topic => el('li', '', topic.title)));
            topics.setAttribute('role', 'list');
            return el('li', '', cover(course), el('p', 'course-kicker', course.category), el('h3', '', course.title),
                isEnrolled(course) ? el('p', 'course-enrolled', icon('check-circle-fill'), 'Enrolled')
                    : hasPrices() ? el('p', 'course-price', priceText(course)) : null, topics, outlineButton(course));
        }));
        compareDialog.showModal();
        compareDialog.scrollTop = 0;
        $('compareTitle').focus({ preventScroll: true });
    }

    compare.addEventListener('click', () => { opener = compare; showCompare(); });
    root.addEventListener('click', event => {
        // The whole card is a pointer target; its button is the keyboard and screen reader control.
        const button = event.target.closest('button[data-course]') || event.target.closest('.course-card')?.querySelector('button[data-course]');
        if (!event.target.closest('button') && String(getSelection())) return;
        const course = button && catalog.find(item => item.id === button.dataset.course);
        if (!course) return;
        if (!compareDialog.contains(button)) opener = button;
        showOutline(course, button.closest('.course-card, .compare-grid > li').querySelector('.course-cover'));
    });
    const shown = () => catalog.find(item => item.id === outlineDialog.dataset.course);
    $('courseEnroll').addEventListener('click', () => showPayment(shown()));
    $('courseToOutline').addEventListener('click', () => {
        showOutlineView(shown());
        ($('courseEnroll').hidden ? $('courseTitle') : $('courseEnroll')).focus({ preventScroll: true });
    });
    const close = dialog => dialog === outlineDialog ? closeOutline() : dialog.close();
    for (const dialog of [outlineDialog, compareDialog]) {
        dialog.querySelectorAll('[data-course-close]').forEach(button => button.addEventListener('click', () => close(dialog)));
        dialog.addEventListener('cancel', event => { event.preventDefault(); close(dialog); });
        dialog.addEventListener('click', event => {
            if (event.target !== dialog) return;
            const box = dialog.getBoundingClientRect();
            if (event.clientX < box.left || event.clientX > box.right || event.clientY < box.top || event.clientY > box.bottom) close(dialog);
        });
        dialog.addEventListener('close', () => {
            if (!outlineDialog.open && !compareDialog.open && opener?.getClientRects().length) opener.focus({ preventScroll: true });
        });
    }
    window.addEventListener('popstate', () => {
        if (location.hash === '#tab-courses') return;
        for (const dialog of [outlineDialog, compareDialog]) if (dialog.open) dialog.close();
    });
})();
