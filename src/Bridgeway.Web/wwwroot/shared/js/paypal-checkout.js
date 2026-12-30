// One-time PayPal payment, shared by courses and Student Plus.
// The server sets the amount, takes the payment and records the result; this only opens PayPal.
(() => {
    'use strict';
    const api = '/api/course-checkout';
    let sdk = null;
    function loadPayPal(setup) {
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

    window.BridgewayCheckout = {
        money: (amount, currency) => amount.toLocaleString('en-US', { style: 'currency', currency }) + ' ' + currency,

        /* mount: where the buttons go. isOpen(): this product is still on screen. isCurrent(): so is this payment step.
           say(text, failed): failed marks a payment that did not go through. onPaid(step): the server confirmed it. restart(notice): show fresh buttons with a message. */
        async pay({ setup, id, amount, terms, notice, pendingText, mount, say, isOpen, isCurrent, onPaid, restart }) {
            function action(label, run) {
                if (!isOpen()) return;
                const button = document.createElement('button');
                button.type = 'button';
                button.textContent = label;
                button.addEventListener('click', run);
                mount.replaceChildren(button);
            }
            const capture = orderId => window.BridgewayApi.post(api + '/' + orderId + '/capture');
            function settle(step) {
                if (step.state === 'enrolled') return onPaid(step);
                say(pendingText);
                action('Check payment', async () => {
                    say('Checking the payment…');
                    try { settle(await capture(step.orderId)); }
                    catch (error) { say(error.message); }
                });
            }

            if (!notice) say('Loading PayPal…');
            let paypal;
            try { paypal = await loadPayPal(setup); }
            catch {
                if (!isCurrent()) return;
                say('PayPal did not load. Check your connection.');
                action('Try again', () => restart());
                return;
            }
            if (!isCurrent()) return;
            say(notice || terms, Boolean(notice));
            let orderId = null;
            let reason = null; // PayPal wraps errors, so keep the readable one.
            let early = null;
            try {
                await paypal.Buttons({
                    style: { layout: 'vertical', color: 'gold', shape: 'rect', height: 46 },
                    async createOrder() {
                        reason = early = null;
                        say(terms);
                        try {
                            const step = await window.BridgewayApi.post(api, { courseId: id, amount });
                            orderId = step.orderId;
                            if (step.state === 'approve') return step.payPalOrderId;
                            early = step; // An earlier payment was found, so there is nothing new to approve.
                        } catch (error) { reason = error.message; }
                        throw new Error('checkout-stopped');
                    },
                    async onApprove() {
                        say('Confirming your payment…');
                        try { settle(await capture(orderId)); }
                        catch (error) {
                            // A filled card form still points at the old order, so offer fresh buttons.
                            if (isCurrent()) restart(error.message);
                        }
                    },
                    onCancel() { say('Payment cancelled. You were not charged.'); },
                    onError() {
                        if (early) settle(early);
                        else say(reason || 'PayPal could not finish. Try again; an earlier payment is checked first.', true);
                    }
                }).render(mount);
            } catch {
                if (isCurrent()) say('The PayPal button did not load. Close this window and open it again.');
            }
        }
    };
})();
