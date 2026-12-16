/* Signature pad for the three completion steps: the company evaluation, the academic assessment and the college's
   confirmation. A person draws with mouse, touch or pen, or types their name. Either way the browser sends one PNG; the
   printed name and title are added by the server from the signer's own account. Strokes are kept as points, so the
   signature survives a resize or a failed submit. */
(() => {
  'use strict';
  const EXPORT_W = 600, EXPORT_H = 200, INK = '#17365d';
  const SCRIPT_FONT = "'Segoe Script','Brush Script MT','Snell Roundhand','Apple Chancery','URW Chancery L',cursive";
  let count = 0;

  function el(tag, text, cls) {
    const node = document.createElement(tag);
    if (text != null) node.textContent = text;
    if (cls) node.className = cls;
    return node;
  }

  function drawStrokes(context, strokes, width, height, scale) {
    context.lineCap = 'round';
    context.lineJoin = 'round';
    context.strokeStyle = INK;
    context.fillStyle = INK;
    for (const stroke of strokes) {
      const points = stroke.map(([x, y, p]) => [x * width, y * height, p]);
      if (points.length === 1) {
        context.beginPath();
        context.arc(points[0][0], points[0][1], 1.6 * scale, 0, Math.PI * 2);
        context.fill();
        continue;
      }
      // Smooth curve through the midpoints; pen pressure changes the width a little.
      for (let i = 1; i < points.length; i++) {
        const [x0, y0] = i === 1 ? points[0] : [(points[i - 2][0] + points[i - 1][0]) / 2, (points[i - 2][1] + points[i - 1][1]) / 2];
        const [cx, cy, p] = points[i - 1];
        const [x1, y1] = [(points[i - 1][0] + points[i][0]) / 2, (points[i - 1][1] + points[i][1]) / 2];
        context.lineWidth = (2.2 + 1.6 * (p || 0.5)) * scale;
        context.beginPath();
        context.moveTo(x0, y0);
        context.quadraticCurveTo(cx, cy, i === points.length - 1 ? points[i][0] : x1, i === points.length - 1 ? points[i][1] : y1);
        context.stroke();
      }
    }
  }

  function drawTyped(context, text, width, height) {
    let size = Math.round(height * 0.42);
    context.fillStyle = INK;
    context.textAlign = 'center';
    context.textBaseline = 'alphabetic';
    context.font = `${size}px ${SCRIPT_FONT}`;
    while (context.measureText(text).width > width * 0.9 && size > 18) context.font = `${--size}px ${SCRIPT_FONT}`;
    context.fillText(text, width / 2, height * 0.68);
  }

  /**
   * options.name: the signer's name (from their account) prefilled for typing.
   * options.statement: what signing confirms, shown above the pad.
   */
  function create({ name = '', statement = '' } = {}) {
    const id = 'bw-signature-' + (++count);
    const root = el('section', null, 'bw-signature');
    root.setAttribute('aria-labelledby', id + '-title');
    const head = el('div', null, 'bw-signature-head');
    const title = el('h3', 'Your signature', 'bw-signature-title');
    title.id = id + '-title';
    const modes = el('div', null, 'bw-signature-modes');
    modes.setAttribute('role', 'radiogroup');
    modes.setAttribute('aria-label', 'How to sign');
    const drawMode = el('button', 'Draw', 'bw-signature-mode');
    const typeMode = el('button', 'Type', 'bw-signature-mode');
    for (const button of [drawMode, typeMode]) { button.type = 'button'; button.setAttribute('role', 'radio'); }
    modes.append(drawMode, typeMode);
    head.append(title, modes);
    const intro = statement ? el('p', statement, 'bw-signature-statement') : null;
    if (intro) intro.id = id + '-statement';

    // Draw mode
    const surface = el('div', null, 'bw-signature-surface');
    const canvas = el('canvas', null, 'bw-signature-canvas');
    canvas.setAttribute('role', 'img');
    canvas.setAttribute('aria-label', 'Signature drawing area. Draw with a mouse, finger or pen, or choose Type to type your name.');
    const hint = el('span', 'Sign here', 'bw-signature-hint');
    hint.setAttribute('aria-hidden', 'true');
    const baseline = el('span', null, 'bw-signature-baseline');
    baseline.setAttribute('aria-hidden', 'true');
    surface.append(canvas, baseline, hint);

    // Type mode
    const typed = el('div', null, 'bw-signature-typed');
    const typedLabel = el('label', 'Type your full name', 'bw-signature-typed-label');
    const input = el('input', null, 'bw-input bw-signature-input');
    input.id = id + '-typed';
    typedLabel.htmlFor = input.id;
    input.autocomplete = 'name';
    input.maxLength = 80;
    input.value = name;
    const preview = el('p', null, 'bw-signature-typed-preview');
    preview.setAttribute('aria-hidden', 'true');
    preview.style.fontFamily = SCRIPT_FONT;
    typed.append(typedLabel, input, preview);

    const foot = el('div', null, 'bw-signature-foot');
    const note = el('p', 'Your name and title are added from your account.', 'bw-signature-note');
    const clear = el('button', 'Clear', 'bw-signature-clear');
    clear.type = 'button';
    foot.append(note, clear);
    root.append(head);
    if (intro) root.append(intro);
    root.append(surface, typed, foot);
    if (intro) canvas.setAttribute('aria-describedby', intro.id);

    let mode = 'draw', strokes = [], active = null, disabled = false;
    const listeners = new Set();
    const changed = () => listeners.forEach(fn => fn());

    function size() {
      const width = Math.max(1, surface.clientWidth), height = Math.round(width / 3);
      const ratio = Math.min(window.devicePixelRatio || 1, 3);
      canvas.style.height = height + 'px';
      canvas.width = Math.round(width * ratio);
      canvas.height = Math.round(height * ratio);
      paint();
    }
    function paint() {
      const context = canvas.getContext('2d');
      context.clearRect(0, 0, canvas.width, canvas.height);
      drawStrokes(context, strokes, canvas.width, canvas.height, canvas.width / 600);
      hint.hidden = strokes.length > 0;
      clear.disabled = disabled || (mode === 'draw' ? strokes.length === 0 : input.value.trim() === '');
    }
    function point(event) {
      const box = canvas.getBoundingClientRect();
      return [Math.min(1, Math.max(0, (event.clientX - box.left) / box.width)), Math.min(1, Math.max(0, (event.clientY - box.top) / box.height)),
        event.pointerType === 'pen' && event.pressure ? event.pressure : 0.5];
    }
    canvas.addEventListener('pointerdown', event => {
      if (disabled || event.button > 0) return;
      event.preventDefault();
      // Opened while hidden (a closed dialog or a background tab): size the canvas now.
      if (canvas.style.height !== Math.round(surface.clientWidth / 3) + 'px') size();
      canvas.setPointerCapture(event.pointerId);
      active = [point(event)];
      strokes.push(active);
      paint();
    });
    canvas.addEventListener('pointermove', event => {
      if (!active) return;
      for (const sample of event.getCoalescedEvents?.() || [event]) active.push(point(sample));
      paint();
    });
    const finish = () => { if (active) { active = null; changed(); } };
    canvas.addEventListener('pointerup', finish);
    canvas.addEventListener('pointercancel', finish);
    canvas.addEventListener('lostpointercapture', finish);

    function setMode(next) {
      mode = next;
      drawMode.setAttribute('aria-checked', String(mode === 'draw'));
      typeMode.setAttribute('aria-checked', String(mode === 'type'));
      drawMode.tabIndex = mode === 'draw' ? 0 : -1;
      typeMode.tabIndex = mode === 'type' ? 0 : -1;
      surface.hidden = mode !== 'draw';
      typed.hidden = mode !== 'type';
      root.dataset.mode = mode;
      if (mode === 'draw') requestAnimationFrame(size);
      preview.textContent = input.value.trim() || ' ';
      paint();
      changed();
    }
    drawMode.addEventListener('click', () => setMode('draw'));
    typeMode.addEventListener('click', () => { setMode('type'); input.focus(); });
    modes.addEventListener('keydown', event => {
      if (!['ArrowLeft', 'ArrowRight', 'ArrowUp', 'ArrowDown'].includes(event.key)) return;
      event.preventDefault();
      setMode(mode === 'draw' ? 'type' : 'draw');
      (mode === 'draw' ? drawMode : typeMode).focus();
    });
    input.addEventListener('input', () => { preview.textContent = input.value.trim() || ' '; paint(); changed(); });
    clear.addEventListener('click', () => {
      if (mode === 'draw') strokes = [];
      else input.value = '';
      preview.textContent = input.value.trim() || ' ';
      paint();
      changed();
      (mode === 'draw' ? canvas : input).focus?.();
    });
    canvas.tabIndex = -1;
    new ResizeObserver(() => { if (mode === 'draw') size(); }).observe(surface);
    setMode('draw');

    return {
      element: root,
      /** True when there is nothing to send yet. */
      isEmpty: () => mode === 'draw' ? !strokes.some(stroke => stroke.length > 2) : input.value.trim().length < 2,
      /** The signature as a PNG data URL, or null when it is empty. */
      value() {
        if (this.isEmpty()) return null;
        const out = document.createElement('canvas');
        out.width = EXPORT_W;
        out.height = EXPORT_H;
        const context = out.getContext('2d');
        if (mode === 'draw') drawStrokes(context, strokes, EXPORT_W, EXPORT_H, 1);
        else drawTyped(context, input.value.trim(), EXPORT_W, EXPORT_H);
        return out.toDataURL('image/png');
      },
      onChange(fn) { listeners.add(fn); },
      setDisabled(value) {
        disabled = value;
        for (const control of [drawMode, typeMode, input]) control.disabled = value;
        root.classList.toggle('is-disabled', value);
        paint();
      },
      focus: () => (mode === 'draw' ? drawMode : input).focus()
    };
  }

  /** A short line that says who signed and when, for a signed evaluation or assessment. */
  function status(signature) {
    const line = el('p', null, 'bw-signature-status');
    const icon = el('i', null, 'bi bi-pen');
    icon.setAttribute('aria-hidden', 'true');
    const when = new Date(signature.signedAt).toLocaleDateString(undefined, { day: 'numeric', month: 'short', year: 'numeric' });
    line.append(icon, el('span', `Signed by ${signature.name} · ${signature.title} · ${when}`));
    return line;
  }

  window.BridgewaySignature = { create, status };
})();
