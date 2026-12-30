// Student course catalog, server-authorized lessons and one-time PayPal checkout.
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
    const readable = course => course.price === 0 || isEnrolled(course) || course.topics.some(topic => topic.content);
    const offerFor = course => setup?.clientId ? setup.offers.find(offer => offer.courseId === course.id) : undefined;
    const money = amount => window.BridgewayCheckout.money(amount, setup.currency);

    function cover(course) {
        const template = $('cover-' + course.slug) || $('cover-default');
        const node = el('div', 'course-cover', template.content.firstElementChild.cloneNode(true));
        node.dataset.cover = template.id.slice(6);
        return node;
    }
    function outlineButton(course) {
        const label = readable(course) ? 'Open lessons' : 'View outline';
        const button = el('button', 'course-open', label, icon('arrow-right'));
        button.type = 'button';
        button.dataset.course = course.id;
        button.setAttribute('aria-haspopup', 'dialog');
        button.setAttribute('aria-label', label + ': ' + course.title);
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
        const menu = el('details', 'course-menu');
        const trigger = el('summary', '', icon('three-dots'));
        trigger.setAttribute('aria-label', 'More options for ' + course.title);
        const report = el('button', '', icon('flag'), 'Report course');
        report.type = 'button';
        report.onclick = () => {
            menu.open = false;
            window.BridgewayCycle.reportCourse(course);
        };
        menu.append(trigger, report);
        menu.addEventListener('keydown', event => {
            if (event.key === 'Escape') { menu.open = false; trigger.focus(); }
        });
        node.append(menu);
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
                : catalog.some(readable) ? 'Open your lessons or explore other courses.'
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

    // Payment runs in the shared checkout; this shows its messages and the result.
    const showing = course => outlineDialog.open && outlineDialog.dataset.course === course.id;
    function say(course, text) { if (showing(course)) $('courseStatus').textContent = text; }
    function paid(course, step) {
        if (!isEnrolled(course)) setup.enrolled.push(course.id);
        grid.replaceChildren(...catalog.map(card));
        load();
        opener = grid.querySelector('[data-course="' + course.id + '"]');
        if (!showing(course)) return;
        if (step.orderId) showSuccess(course, step);
        else {
            showOutlineView(course);
            $('courseTitle').focus({ preventScroll: true });
        }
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
        $('courseStart').hidden = true;
        $('courseEnroll').hidden = !outline || !offer;
        $('courseBack').hidden = name === 'payment' || Boolean(offer);
        outlineDialog.querySelector('.course-detail').scrollTop = 0;
        return paymentView;
    }
    function showOutlineView(course) {
        const offer = readable(course) ? undefined : offerFor(course);
        setView('outline', offer);
        $('courseStatus').textContent = readable(course) ? (course.price === 0 ? 'Free access' : 'Enrolled')
            : !setup ? 'Payment options did not load. Reload the page to try again.'
            : offer ? termsFor(offer) : 'Enrollment is closed';
    }
    function showSuccess(course, step) {
        setView('success');
        $('courseSuccessText').textContent = 'You are now enrolled in ' + course.title + '.';
        $('courseSuccessAmount').textContent = money(step.amount);
        $('courseSuccessOrder').textContent = step.orderId.slice(0, 8).toUpperCase();
        $('courseStatus').textContent = 'Your lessons are ready.';
        $('courseStart').hidden = false;
        $('courseSuccessTitle').focus({ preventScroll: true });
    }
    function showPayment(course, notice) {
        const offer = offerFor(course);
        if (!offer) return showOutlineView(course);
        const view = setView('payment', offer);
        if (!notice) $('coursePaymentTitle').focus({ preventScroll: true });
        return window.BridgewayCheckout.pay({
            setup, id: course.id, amount: offer.amount, terms: termsFor(offer), notice, mount: $('coursePay'),
            pendingText: 'PayPal is still processing this payment. You will be enrolled when it clears.',
            say: text => say(course, text),
            isOpen: () => showing(course),
            isCurrent: () => view === paymentView && showing(course),
            onPaid: step => paid(course, step),
            restart: message => showPayment(course, message)
        });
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
            $('courseKicker').textContent = course.category + ' · ' + plural(course.topics.length, 'lesson');
            $('courseOutlineTitle').textContent = readable(course) ? 'Lessons' : 'Course outline';
            $('courseTitle').textContent = course.title;
            $('courseDescription').textContent = course.description;
            price.textContent = priceText(course);
            $('courseSteps').replaceChildren(...course.topics.map((topic, index) => {
                const item = el('li', '', el('strong', '', topic.title));
                if (topic.description) item.append(el('p', '', topic.description));
                if (readable(course) && topic.content) {
                    const lesson = el('details', 'course-lesson', el('summary', '', 'Read lesson'), el('p', '', topic.content));
                    lesson.open = index === 0;
                    if (topic.videoUrl) {
                        const video = el('a', '', icon('youtube'), ' Watch on YouTube ', icon('box-arrow-up-right'));
                        video.href = topic.videoUrl;
                        video.target = '_blank';
                        video.rel = 'noopener noreferrer';
                        lesson.append(video);
                    }
                    item.append(lesson);
                }
                return item;
            }));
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
        if (target) opener = target.closest('.course-card').querySelector('button[data-course]');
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
    $('courseStart').onclick = async () => {
        const id = outlineDialog.dataset.course;
        await load();
        const course = catalog.find(item => item.id === id);
        if (!outlineDialog.open || outlineDialog.dataset.course !== id) return;
        if (course?.topics.some(topic => topic.content)) showOutline(course, null);
        else $('courseStatus').textContent = 'Lessons could not be refreshed. Try again.';
    };
    document.addEventListener('click', event => {
        grid.querySelectorAll('.course-menu[open]').forEach(menu => { if (!menu.contains(event.target)) menu.open = false; });
    });
    root.addEventListener('click', event => {
        if (event.target.closest('.course-menu')) return;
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
