/* The Bridgeway completion certificate, drawn from the server's certificate snapshot. One drawing serves the preview,
   the larger view and the PDF, so all three always match. A diagonal watermark carries the serial number, and the three
   signatures (host company, academic supervisor, college) sit in a row at the foot. Certificates issued before
   signatures existed are drawn without the signature row. The PDF is a picture of this drawing, so the watermark and
   signatures are part of it. */
(() => {
  'use strict';
  const W = 1600, H = 1000, NAVY = '#17365d', SILVER = '#9ab0cb', MUTED = '#4a6283';
  const ROLE_LABEL = { Company: 'Host company', Supervisor: 'Academic supervisor', College: 'College administrator' };

  function el(tag, text, cls) {
    const node = document.createElement(tag);
    if (text != null) node.textContent = text;
    if (cls) node.className = cls;
    return node;
  }
  const day = value => new Date(value.length === 10 ? value + 'T00:00:00' : value)
    .toLocaleDateString('en-GB', { day: 'numeric', month: 'long', year: 'numeric' });

  function loadImage(src) {
    return new Promise(resolve => {
      const image = new Image();
      image.onload = () => resolve(image);
      image.onerror = () => resolve(null);
      image.src = src;
    });
  }

  function fit(x, text, size, weight, max, family = 'Arial, "Segoe UI", Tahoma, sans-serif') {
    x.font = `${weight} ${size}px ${family}`;
    while (x.measureText(text).width > max && size > 12) x.font = `${weight} ${--size}px ${family}`;
  }
  function line(x, text, cx, y, size, weight = '400', max = 1340, color = NAVY) {
    fit(x, text, size, weight, max);
    x.fillStyle = color;
    x.fillText(text, cx, y, max);
  }

  function background(x) {
    const gradient = x.createLinearGradient(0, 0, W, H);
    gradient.addColorStop(0, '#edf3fc');
    gradient.addColorStop(.45, '#ffffff');
    gradient.addColorStop(1, '#c5d5e9');
    x.fillStyle = gradient;
    x.fillRect(0, 0, W, H);
    x.strokeStyle = SILVER;
    x.lineWidth = 3;
    x.strokeRect(32, 32, W - 64, H - 64);
    x.lineWidth = 1.5;
    x.strokeRect(48, 48, W - 96, H - 96);
    x.strokeStyle = '#b9cce2';
    x.lineWidth = 2;
    for (let i = 0; i < 7; i++) { x.beginPath(); x.arc(1550, 60, 120 + i * 35, 0, Math.PI * 2); x.stroke(); }
    // Kept small so it never reaches the signature row.
    for (let i = 0; i < 3; i++) { x.beginPath(); x.arc(48, 952, 60 + i * 26, 0, Math.PI * 2); x.stroke(); }
  }

  // Faint repeated serial across the whole page, under the text, so a copy or a crop still shows which certificate it is.
  function watermark(x, serial) {
    x.save();
    x.beginPath();
    x.rect(48, 48, W - 96, H - 96);
    x.clip();
    x.translate(W / 2, H / 2);
    x.rotate(-Math.PI / 7);
    x.fillStyle = 'rgba(23, 54, 93, 0.058)';
    x.textAlign = 'center';
    x.font = '700 26px Arial, sans-serif';
    const text = `BRIDGEWAY  ·  ${serial}  ·  `;
    const step = x.measureText(text).width;
    for (let row = -8; row <= 8; row++) {
      for (let col = -3; col <= 3; col++) x.fillText(text, col * step + (row % 2) * step / 2, row * 112);
    }
    x.restore();
    // A large centred mark that a scanner or photo keeps.
    x.save();
    x.translate(W / 2, H / 2 + 20);
    x.rotate(-Math.PI / 7);
    x.textAlign = 'center';
    x.fillStyle = 'rgba(23, 54, 93, 0.085)';
    x.font = '800 190px Arial, sans-serif';
    x.fillText('BRIDGEWAY', 0, 60);
    x.restore();
  }

  function seal(x, cx, cy) {
    x.save();
    x.strokeStyle = SILVER;
    x.lineWidth = 2;
    for (const r of [46, 38]) { x.beginPath(); x.arc(cx, cy, r, 0, Math.PI * 2); x.stroke(); }
    x.fillStyle = NAVY;
    x.textAlign = 'center';
    x.font = '700 15px Arial, sans-serif';
    x.fillText('VERIFIED', cx, cy - 2);
    x.font = '600 11px Arial, sans-serif';
    x.fillText('TRAINING', cx, cy + 15);
    x.restore();
  }

  function signatureBlock(x, signature, image, cx) {
    const boxW = 330, top = 718, bottom = 802;
    if (image) {
      const scale = Math.min(boxW / image.width, (bottom - top) / image.height);
      const w = image.width * scale, h = image.height * scale;
      x.drawImage(image, cx - w / 2, bottom - h, w, h);
    }
    x.strokeStyle = '#8fa7c6';
    x.lineWidth = 1.5;
    x.beginPath(); x.moveTo(cx - boxW / 2, 810); x.lineTo(cx + boxW / 2, 810); x.stroke();
    line(x, signature.name, cx, 842, 23, '700', boxW);
    line(x, signature.title, cx, 870, 16, '400', boxW + 30, MUTED);
    // The role is named once: skipped here when the title already starts with it (the supervisor's does).
    const role = ROLE_LABEL[signature.role] || signature.role;
    const roleNamed = signature.title.toLowerCase().startsWith(role.toLowerCase());
    line(x, `${roleNamed ? '' : role + ' · '}Signed ${day(signature.signedAt)}`, cx, 895, 14, '400', boxW + 30, MUTED);
  }

  function verificationUrl(certificate) {
    return new URL('/verify/' + encodeURIComponent(certificate.serialNumber), location.origin).href;
  }

  // Draw whole pixels and a four-module white margin so the code survives PDF compression.
  function verificationCode(x, certificate) {
    const qr = window.qrcode(0, 'M');
    qr.addData(verificationUrl(certificate));
    qr.make();
    const count = qr.getModuleCount();
    const unit = Math.min(6, Math.floor(276 / (count + 8)));
    const side = unit * (count + 8);
    const start = 64;
    x.fillStyle = '#fff';
    x.fillRect(start, start, side, side);
    x.fillStyle = NAVY;
    for (let row = 0; row < count; row++) {
      for (let col = 0; col < count; col++) {
        if (qr.isDark(row, col)) x.fillRect(start + (col + 4) * unit, start + (row + 4) * unit, unit, unit);
      }
    }
    line(x, 'Scan to verify', start + side / 2, start + side + 18, 17, '600', 200);
  }

  /** Draws the certificate. Returns the canvas and a promise that settles once the signature images are drawn. */
  function render(certificate) {
    const canvas = document.createElement('canvas');
    canvas.width = W;
    canvas.height = H;
    canvas.className = 'bw-certificate-canvas';
    canvas.setAttribute('role', 'img');
    const signatures = certificate.signatures || [];
    canvas.setAttribute('aria-label', `Bridgeway completion certificate for ${certificate.studentName}: ${certificate.verifiedHours} verified training hours with ` +
      `${certificate.companyName}. ${signatures.length ? 'Signed by ' + signatures.map(s => `${s.name} (${ROLE_LABEL[s.role] || s.role})`).join(', ') + '. ' : ''}` +
      `Serial ${certificate.serialNumber}.`);
    const x = canvas.getContext('2d');
    x.textAlign = 'center';
    x.textBaseline = 'alphabetic';
    background(x);
    watermark(x, certificate.serialNumber);
    verificationCode(x, certificate);

    const signed = signatures.length > 0;
    line(x, 'BRIDGEWAY', 800, 118, 34, '700');
    line(x, 'CERTIFICATE OF INTERNSHIP COMPLETION', 800, 162, 20, '600', 1200, MUTED);
    line(x, 'This certifies that', 800, signed ? 242 : 300, 25, '400', 1340, MUTED);
    line(x, certificate.studentName, 800, signed ? 312 : 380, 60, '700', 890);
    line(x, `Student ID ${certificate.studentNumber || '—'}`, 800, signed ? 352 : 425, 21, '400', 1340, MUTED);
    line(x, `completed ${certificate.verifiedHours} verified training hours with`, 800, signed ? 412 : 495, 26);
    line(x, certificate.companyName, 800, signed ? 460 : 545, 34, '700');
    line(x, certificate.roleTitle || 'Internship training', 800, signed ? 500 : 588, 24, '400', 1340, MUTED);
    line(x, `${day(certificate.startDate)} — ${day(certificate.endDate)}`, 800, signed ? 538 : 628, 22, '400', 1340, MUTED);
    line(x, certificate.collegeName, 800, signed ? 600 : 700, 28, '600');
    seal(x, 1400, signed ? 560 : 640);

    const footer = `${certificate.serialNumber} · Issued ${day(certificate.issuedAt)}`;
    let ready;
    if (signed) {
      x.strokeStyle = '#8fa7c6';
      x.lineWidth = 1;
      x.beginPath(); x.moveTo(250, 650); x.lineTo(1350, 650); x.stroke();
      line(x, 'Signed by', 800, 690, 17, '600', 400, MUTED);
      const order = ['Company', 'Supervisor', 'College'];
      const sorted = [...signatures].sort((a, b) => order.indexOf(a.role) - order.indexOf(b.role));
      const columns = sorted.length === 1 ? [800] : sorted.length === 2 ? [560, 1040] : [370, 800, 1230];
      ready = Promise.all(sorted.map(s => loadImage(s.image))).then(images => {
        sorted.forEach((s, i) => signatureBlock(x, s, images[i], columns[i]));
        line(x, footer + ' · Signed electronically in Bridgeway', 800, 935, 15, '400', 1340, MUTED);
      });
    } else {
      x.strokeStyle = '#8fa7c6';
      x.beginPath(); x.moveTo(250, 760); x.lineTo(1350, 760); x.stroke();
      line(x, 'Completion approved by the college administrator', 800, 810, 21, '400', 1340, MUTED);
      line(x, footer, 800, 920, 17, '400', 1340, MUTED);
      ready = Promise.resolve();
    }
    return { canvas, ready };
  }

  /** A one-page PDF holding the certificate drawing. */
  function pdf(canvas) {
    const jpeg = Uint8Array.from(atob(canvas.toDataURL('image/jpeg', .94).split(',')[1]), c => c.charCodeAt(0));
    const encoder = new TextEncoder(), parts = [], offsets = [0];
    let length = 0;
    const push = v => { const bytes = typeof v === 'string' ? encoder.encode(v) : v; parts.push(bytes); length += bytes.length; };
    const obj = (id, body) => { offsets[id] = length; push(`${id} 0 obj\n${body}\nendobj\n`); };
    push('%PDF-1.4\n');
    obj(1, '<< /Type /Catalog /Pages 2 0 R >>');
    obj(2, '<< /Type /Pages /Kids [3 0 R] /Count 1 >>');
    obj(3, '<< /Type /Page /Parent 2 0 R /MediaBox [0 0 800 500] /Resources << /XObject << /Im0 4 0 R >> >> /Contents 5 0 R >>');
    offsets[4] = length;
    push(`4 0 obj\n<< /Type /XObject /Subtype /Image /Width ${W} /Height ${H} /ColorSpace /DeviceRGB /BitsPerComponent 8 /Filter /DCTDecode /Length ${jpeg.length} >>\nstream\n`);
    push(jpeg);
    push('\nendstream\nendobj\n');
    const stream = 'q 800 0 0 500 0 0 cm /Im0 Do Q';
    obj(5, `<< /Length ${stream.length} >>\nstream\n${stream}\nendstream`);
    const start = length;
    push('xref\n0 6\n0000000000 65535 f \n');
    for (let i = 1; i < 6; i++) push(`${String(offsets[i]).padStart(10, '0')} 00000 n \n`);
    push(`trailer\n<< /Size 6 /Root 1 0 R >>\nstartxref\n${start}\n%%EOF`);
    return new Blob(parts, { type: 'application/pdf' });
  }

  async function download(certificate) {
    const { canvas, ready } = render(certificate);
    await ready;
    const url = URL.createObjectURL(pdf(canvas));
    const link = el('a');
    link.href = url;
    link.download = `Bridgeway-${certificate.serialNumber}.pdf`;
    document.body.append(link);
    link.click();
    link.remove();
    setTimeout(() => URL.revokeObjectURL(url), 10000);
  }

  /** The certificate preview with its actions: view larger and download PDF. */
  function card(certificate, { dialog } = {}) {
    const section = el('section', null, 'bw-certificate');
    const preview = el('div', null, 'bw-certificate-preview');
    preview.append(render(certificate).canvas);
    const signatures = certificate.signatures || [];
    const summary = el('p', signatures.length
      ? `Signed by ${signatures.length === 3 ? 'the host company, the academic supervisor and the college' : signatures.map(s => ROLE_LABEL[s.role] || s.role).join(', ')}.`
      : 'Issued before electronic signatures were added.', 'bw-certificate-summary');
    const actions = el('div', null, 'bw-certificate-actions');
    const larger = el('button', 'View larger', 'cycle-button');
    larger.type = 'button';
    larger.addEventListener('click', () => {
      const content = el('div', null, 'bw-certificate-large');
      content.append(render(certificate).canvas);
      const open = dialog || window.BridgewayCycle?.dialog;
      const shown = open?.('Completion certificate', content);
      shown?.classList.add('bw-certificate-dialog');
    });
    const save = el('button', 'Download PDF', 'cycle-button is-primary');
    save.type = 'button';
    save.addEventListener('click', async () => {
      save.disabled = true;
      try { await download(certificate); } finally { save.disabled = false; }
    });
    const copy = el('button', 'Copy verification link', 'cycle-button');
    copy.type = 'button';
    const notice = el('p', 'Anyone with the link or QR code can see the student�s name and internship details.', 'bw-certificate-summary');
    notice.setAttribute('role', 'status');
    copy.addEventListener('click', async () => {
      const url = verificationUrl(certificate);
      try {
        await navigator.clipboard.writeText(url);
        notice.textContent = 'Link copied. Anyone with it can see the student�s name and internship details.';
      } catch {
        const field = el('input');
        field.readOnly = true;
        field.value = url;
        field.setAttribute('aria-label', 'Verification link');
        notice.replaceChildren('Copy this public verification link: ', field);
        field.select();
      }
    });
    actions.append(larger, copy, save);
    section.append(preview, summary, actions, notice);
    return section;
  }

  window.BridgewayCertificate = { render, card, download, pdf };
})();
