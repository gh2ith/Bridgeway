/* Attendance reads and writes the scoped server records. QR tokens are used only to render or scan a code. */
document.addEventListener('DOMContentLoaded', () => {
  'use strict';

  const api = window.BridgewayApi;
  const ui = window.BridgewayCycle;
  const role = { Student: 'student', CompanyAdmin: 'company', Supervisor: 'supervisor', CollegeAdmin: 'admin' }[api?.user()?.role];
  const main = document.querySelector('.bw-main-content');
  const sidebar = document.querySelector('.bw-masar-nav');
  if (!role || !ui || !main || !sidebar) return;

  const { E, A, B, field, select } = ui;
  const company = role === 'company';
  const student = role === 'student';
  const supervisor = role === 'supervisor';
  const apiRoot = '/api/attendance';
  const actions = [['CheckIn', 'Check-in'], ['CheckOut', 'Check-out']];
  const statuses = ['Present', 'Absent', 'Excused'];
  const ammanDate = new Intl.DateTimeFormat('en-CA', { timeZone: 'Asia/Amman', year: 'numeric', month: '2-digit', day: '2-digit' });
  const ammanTime = new Intl.DateTimeFormat('en-GB', { timeZone: 'Asia/Amman', hour: '2-digit', minute: '2-digit' });
  const today = () => ammanDate.format(new Date());
  const utc = value => new Date(/(?:Z|[+-]\d{2}:\d{2})$/i.test(value) ? value : `${value}Z`);
  const time = value => value ? ammanTime.format(utc(value)) : 'Not recorded';
  const timestamp = value => `${ammanDate.format(utc(value))} at ${time(value)} (Amman)`;
  const actionLabel = action => action === 'CheckIn' ? 'check-in' : 'check-out';
  // The QR holds a Bridgeway link so a phone camera opens the app; the in-app scanner also accepts the bare code.
  const scanLink = token => `${location.origin}/attend#code=${encodeURIComponent(token)}`;
  const tokenFrom = text => {
    const value = String(text || '').trim();
    const match = value.match(/#code=([^&\s]+)/);
    if (!match) return value;
    try { return decodeURIComponent(match[1]); } catch { return ''; }
  };
  const describe = record => record?.status === 'Present'
    ? record.checkOutAt ? 'Checked out' : record.checkInAt ? 'Checked in' : 'Present'
    : record?.status || 'Not recorded';

  function icon(name) {
    const element = E('i', null, `bi bi-${name}`);
    element.setAttribute('aria-hidden', 'true');
    return element;
  }

  function alert() {
    const element = E('p', '', 'attendance-error');
    element.setAttribute('role', 'alert');
    return element;
  }

  function dialog(title, body) {
    const popup = ui.dialog(title, body);
    popup.classList.add('attendance-dialog');
    return popup;
  }

  const panel = E('section', null, 'bw-tab-panel attendance-panel');
  panel.id = 'tab-attendance';
  panel.dataset.view = role;
  main.append(panel);

  const nav = B('', open);
  nav.className = 'bw-masar-item bw-tab-btn';
  nav.dataset.tab = panel.id;
  nav.dataset.studioTab = panel.id;
  nav.setAttribute('aria-label', 'Attendance');
  nav.title = 'Attendance';
  nav.append(icon('qr-code-scan'), E('span', 'Attendance'));
  const anchor = sidebar.querySelector('[data-tab="tab-progress"],[data-tab="tab-weekly-reports"],[data-tab="tab-reports"],[data-tab="tab-approved"]');
  if (anchor) anchor.after(nav);
  else sidebar.append(nav);
  // The portal's own tab switching only toggles is-active, so drop this button's "current page" mark when another tab takes over.
  new MutationObserver(() => {
    if (!nav.classList.contains('is-active')) nav.removeAttribute('aria-current');
  }).observe(nav, { attributes: true, attributeFilter: ['class'] });

  const heading = E('header', null, 'attendance-heading');
  const refreshButton = B('Refresh attendance', refresh);
  const status = E('p', '', 'attendance-results');
  status.setAttribute('role', 'status');
  const loadError = alert();
  const view = E('div');
  const codeList = E('div');
  const codeError = alert();
  const closeError = alert();
  let placements = [];
  let roster = [];
  let selectedId = null;
  const studentHeader = E('div', null, 'attendance-student-header');
  const supervisorFilters = E('div', null, 'attendance-log-filters');
  const rosterCount = E('span', '', 'attendance-roster-count');
  rosterCount.setAttribute('role', 'status');
  let recordsByPlacement = new Map();
  let openCodes = [];
  let expiryTimer;
  let refreshing = false;
  let loadFailed = false;
  let refreshPending = false;
  let codeLoad = 0;

  heading.append(A(E('div'), E('h2', student ? 'Your attendance' : company ? 'Daily attendance' : 'Student attendance'),
    E('p', company ? 'Issue QR codes, scan students, and review attendance entries. Times use Amman time.'
      : student ? 'Check in and out with your host company. Times use Amman time.'
      : supervisor ? ''
      : 'Read attendance records for students in your scope. Times use Amman time.', 'cycle-muted')), refreshButton);
  panel.append(heading, status, loadError);

  const dateFilter = field('Attendance date (clear for all dates)', today(), 'date');
  const search = field('Find a student', '', 'search');
  const recordFilter = select('Attendance status',
    ['All', 'Checked in', 'Checked out', ...statuses, 'Not recorded', 'Correction requested'], 'All');
  const codeAction = select('Attendance action', actions, 'CheckIn');
  const sharedButton = B('Issue shared QR', issueSharedCode, true);
  const scanButton = B('Scan student QR', scanner);

  if (company) {
    panel.append(A(E('section', null, 'attendance-session-controls'), codeAction.wrap,
      A(E('div', null, 'attendance-actions'), sharedButton, scanButton)), codeError, closeError, codeList);
    updateCompanyControls();
  }

  if (!student) {
    dateFilter.input.max = today();
    if (supervisor) {
      refreshButton.prepend(icon('arrow-clockwise'));
      search.input.placeholder = 'Name, student number or company';
      const reset = B('Clear filters', () => {
        dateFilter.input.value = '';
        recordFilter.input.value = 'All';
        drawStaff();
      });
      supervisorFilters.append(dateFilter.wrap, recordFilter.wrap, reset);
      panel.append(studentHeader);
    } else {
      panel.append(A(E('div', null, 'attendance-toolbar'), dateFilter.wrap, search.wrap, recordFilter.wrap));
    }
    search.input.addEventListener('input', drawStaff);
    recordFilter.input.addEventListener('change', () => {
      if (recordFilter.input.value === 'Correction requested') dateFilter.input.value = '';
      drawStaff();
    });
    dateFilter.input.addEventListener('change', () => {
      if (dateFilter.input.validity.valid) drawStaff();
    });
  }
  panel.append(view);

  function open() {
    if (supervisor) selectedId = null;
    document.querySelectorAll('.bw-tab-panel').forEach(element => element.classList.toggle('is-active', element === panel));
    sidebar.querySelectorAll('[data-tab]').forEach(element => {
      element.classList.toggle('is-active', element === nav);
      if (element === nav) element.setAttribute('aria-current', 'page');
      else element.removeAttribute('aria-current');
    });
    history.replaceState(null, '', '#tab-attendance');
    const title = main.querySelector('h1');
    if (title) title.textContent = 'Attendance';
    const description = document.getElementById('companyPageDescription');
    if (description) description.textContent = 'Record attendance and follow up on corrections.';
    refresh();
    window.scrollTo({ top: 0, behavior: 'instant' });
  }

  async function refresh() {
    if (refreshing) {
      refreshPending = true;
      return;
    }
    refreshing = true;
    refreshButton.disabled = true;
    loadError.textContent = '';
    loadFailed = false;
    status.textContent = 'Loading attendance…';
    const codesRefresh = company ? refreshCodes() : null;
    try {
      let allPlacements;
      if (supervisor) {
        roster = [];
        studentHeader.replaceChildren();
        view.replaceChildren();
        const [students, summaries] = await Promise.all([api.get(apiRoot + '/students'), api.get('/api/placements')]);
        allPlacements = summaries;
        const latest = new Map();
        for (const item of summaries) {
          const previous = latest.get(item.studentId);
          if (!previous || item.status === 'Active' || (previous.status !== 'Active' && item.startDate > previous.startDate)) {
            latest.set(item.studentId, item);
          }
        }
        roster = students.map(person => ({ ...person, placement: latest.get(person.studentId) }));
        if (!roster.some(person => person.studentId === selectedId)) selectedId = null;
        if (!selectedId) {
          showRoster();
          return;
        }
      } else allPlacements = await api.get('/api/placements');
      const requestedId = selectedId;
      const nextPlacements = supervisor ? allPlacements.filter(p => p.studentId === requestedId) : allPlacements;
      // One placement that cannot be read (for example, a supervisor assignment that just ended) must not hide the others.
      const results = await Promise.allSettled(nextPlacements.map(placement =>
        api.get(`/api/placements/${placement.placementId}/attendance`)));
      if (supervisor && selectedId !== requestedId) return;
      const failed = results.filter(result => result.status === 'rejected');
      placements = nextPlacements.filter((placement, index) => results[index].status === 'fulfilled');
      recordsByPlacement = new Map(placements.map(placement =>
        [placement.placementId, results[nextPlacements.indexOf(placement)].value]));
      dateFilter.input.max = today();
      if (company) {
        updateCompanyControls();
        drawCodes();
      }
      if (supervisor) showLog(roster.find(person => person.studentId === selectedId), nextPlacements.length);
      else if (student) drawStudent();
      else drawStaff();
      if (failed.length) {
        const shown = placements.length ? ` The other ${placements.length === 1 ? 'placement is' : 'placements are'} shown.` : '';
        loadError.textContent = `Attendance for ${failed.length} ${failed.length === 1 ? 'placement' : 'placements'} could not be loaded: ${failed[0].reason?.message || 'unknown error'}.${shown} Refresh to try again.`;
      }
    } catch (error) {
      loadFailed = true;
      placements = [];
      recordsByPlacement.clear();
      view.replaceChildren();
      if (supervisor && roster.length) {
        loadFailed = false;
        showRoster();
      }
      if (company) {
        updateCompanyControls();
        drawCodes();
      }
      loadError.textContent = error.message;
    } finally {
      await codesRefresh;
      status.textContent = '';
      refreshing = false;
      refreshButton.disabled = false;
      if (refreshPending) {
        refreshPending = false;
        refresh();
      }
    }
  }

  function updateCompanyControls() {
    const hasActive = placements.some(placement => placement.status === 'Active');
    sharedButton.disabled = !hasActive;
    scanButton.disabled = !hasActive;
  }

  async function refreshCodes() {
    const request = ++codeLoad;
    try {
      const codes = await api.get(`${apiRoot}/codes`);
      if (request !== codeLoad) return;
      openCodes = codes;
      codeError.textContent = '';
      drawCodes();
    } catch (error) {
      if (request === codeLoad) codeError.textContent = error.message;
    }
  }

  function drawCodes() {
    clearTimeout(expiryTimer);
    const now = Date.now();
    openCodes = openCodes.filter(code => utc(code.expiresAt).getTime() > now);
    codeList.replaceChildren(E('h3', 'Open attendance codes'));
    if (!openCodes.length) {
      codeList.append(E('p', 'No open codes.', 'attendance-empty'));
      return;
    }

    const list = E('ul', null, 'attendance-open-sessions');
    openCodes.forEach(code => {
      const placement = placements.find(item => item.placementId === code.placementId);
      const label = code.kind === 'Shared' ? 'Shared' : `Individual${placement ? ` for ${placement.studentName}` : ''}`;
      const row = E('li');
      row.append(E('span', `${label} ${actionLabel(code.action)} · Expires at ${time(code.expiresAt)}`));
      if (code.kind === 'Shared') {
        const close = B('Close code', () => closeCode(code.sessionId, close, closeError));
        close.setAttribute('aria-label', `Close shared ${actionLabel(code.action)} code`);
        row.append(close);
      }
      list.append(row);
    });
    codeList.append(list);
    const nextExpiry = Math.min(...openCodes.map(code => utc(code.expiresAt).getTime()));
    expiryTimer = setTimeout(drawCodes, Math.max(0, nextExpiry - Date.now()));
  }

  async function closeCode(sessionId, button, error, onClosed) {
    button.disabled = true;
    error.textContent = '';
    try {
      const confirmed = await window.BridgewayUX.confirmAction({
        title: 'Close this shared code?',
        message: 'Students will need a new code to record attendance.',
        action: 'Close code'
      });
      if (!confirmed) return;
      await api.put(`${apiRoot}/codes/${sessionId}/close`);
      openCodes = openCodes.filter(code => code.sessionId !== sessionId);
      drawCodes();
      onClosed?.();
      ui.say('Shared code closed.');
      await refreshCodes();
    } catch (failure) {
      error.textContent = failure.message;
      if (failure.status === 409 || failure.code === 'conflict') refresh();
      else if (failure.status === 404) refreshCodes();
    } finally {
      button.disabled = false;
    }
  }

  function issueSharedCode() {
    const action = codeAction.input.value;
    showCode(`Shared ${actionLabel(action)} QR`, 'Students scan this QR from their own attendance page.',
      () => api.post(`${apiRoot}/codes`, { kind: 'Shared', action, placementId: null }));
  }

  function showCode(title, instructions, issue) {
    const body = E('div', null, 'attendance-qr-body');
    const imageBox = E('div', null, 'attendance-qr');
    const countdown = E('p', '', 'attendance-countdown');
    const error = alert();
    const controls = E('div', null, 'attendance-actions attendance-qr-actions');
    const newCode = B('New code', generate, true);
    if (student) controls.append(newCode);
    body.append(E('p', instructions), imageBox, countdown, error, controls);
    const popup = dialog(title, body);
    let timer;
    let close;
    let pending = false;
    let canDisplay = true;

    function clearImage() {
      clearInterval(timer);
      imageBox.replaceChildren();
      imageBox.hidden = true;
    }

    function displayImage(token) {
      const qr = window.qrcode(0, 'M');
      qr.addData(scanLink(token));
      qr.make();
      const image = E('img');
      image.src = qr.createDataURL(6, 24);
      image.alt = title;
      imageBox.append(image);
      imageBox.hidden = false;
    }

    function countDown(expiresAt) {
      const left = Math.max(0, Math.ceil((expiresAt - Date.now()) / 1000));
      countdown.textContent = left ? `Expires in ${Math.floor(left / 60)}:${String(left % 60).padStart(2, '0')}` : 'Code expired';
      if (!left) {
        clearImage();
        countdown.setAttribute('role', 'status');
        if (close) close.disabled = true;
      }
    }

    function showIssuedCode({ sessionId, kind, expiresAt, token }) {
      const expiry = utc(expiresAt).getTime();
      if (company && kind === 'Shared') {
        close = B('Close this code', () => closeCode(sessionId, close, error, () => popup.close()));
        controls.append(close);
      }
      if (expiry > Date.now()) {
        try {
          displayImage(token);
        } catch {
          error.textContent = 'The QR image could not be created. Try issuing a new code.';
        }
        timer = setInterval(() => countDown(expiry), 1000);
      }
      countDown(expiry);
    }

    async function generate() {
      if (pending) return;
      pending = true;
      newCode.disabled = true;
      error.textContent = '';
      countdown.removeAttribute('role');
      countdown.textContent = 'Issuing code…';
      clearImage();
      try {
        const issued = await issue();
        if (popup.open && canDisplay) showIssuedCode(issued);
        if (company) refreshCodes();
      } catch (failure) {
        countdown.textContent = '';
        error.textContent = failure.message;
        if (failure.status === 409 || failure.code === 'conflict') refresh();
      } finally {
        pending = false;
        newCode.disabled = false;
      }
    }

    popup.addEventListener('close', () => {
      clearImage();
      if (student && canDisplay) refresh();
    }, { once: true });
    window.addEventListener('pagehide', () => {
      canDisplay = false;
      clearImage();
      popup.close();
    }, { signal: cleanupSignalFor(popup) });
    generate();
  }

  function cleanupSignalFor(popup) {
    const controller = new AbortController();
    popup.addEventListener('close', () => controller.abort(), { once: true });
    return controller.signal;
  }

  function scanner(initialCode) {
    const title = student ? 'Scan company QR' : 'Scan student QR';
    const body = E('div', null, 'attendance-scanner');
    const video = E('video');
    const frame = A(E('div', null, 'attendance-camera'), video, icon('qr-code-scan'));
    const message = E('p', 'Start the camera to scan an attendance QR.', 'attendance-scanner-status');
    message.setAttribute('role', 'status');
    const error = alert();
    video.muted = true;
    video.playsInline = true;
    video.setAttribute('aria-label', 'Attendance QR camera');
    const start = B('Start camera', startCamera, true);
    const stop = B('Stop camera', stopCamera);
    stop.hidden = true;

    const manual = field('Attendance code');
    manual.input.autocomplete = 'off';
    manual.input.spellcheck = false;
    manual.input.maxLength = 400;
    const submit = B('Submit attendance code', () => verify(manual.input.value), true);
    manual.input.addEventListener('keydown', event => {
      if (event.key === 'Enter') {
        event.preventDefault();
        verify(manual.input.value);
      }
    });
    const fallback = A(E('details', null, 'attendance-fallback'), E('summary', 'Enter a code instead'), manual.wrap, submit);

    const upload = field('Read QR from an image', '', 'file');
    upload.input.accept = 'image/png,image/jpeg,image/webp';
    upload.input.addEventListener('change', readImage);
    body.append(E('p', student ? 'Scan the shared code displayed by your company.' : 'Scan the individual code displayed by the student.'),
      frame, message, A(E('div', null, 'attendance-actions'), start, stop), error, fallback, upload.wrap);
    const popup = dialog(title, body);
    let stream;
    let frameRequest;
    let opening = false;
    let reading = false;
    let busy = false;
    let lastFrame = 0;

    function syncControls() {
      start.disabled = opening || reading || busy;
      submit.disabled = busy || reading;
      upload.input.disabled = busy || reading;
      start.hidden = Boolean(stream && !opening);
      stop.hidden = !stream || opening;
    }

    function releaseCamera() {
      cancelAnimationFrame(frameRequest);
      stream?.getTracks().forEach(track => track.stop());
      stream = null;
      video.srcObject = null;
      frame.classList.remove('is-running');
      syncControls();
    }

    function stopCamera() {
      releaseCamera();
      message.textContent = 'Camera stopped. Start it again to scan another QR.';
    }

    async function startCamera() {
      if (opening || stream || busy || reading) return;
      opening = true;
      syncControls();
      error.textContent = '';
      message.textContent = 'Waiting for camera access…';
      try {
        if (!navigator.mediaDevices?.getUserMedia) {
          throw new Error('Camera access needs HTTPS or localhost. Select a QR image or enter its attendance code.');
        }
        if (!window.jsQR) throw new Error('The QR reader could not be loaded. Enter the attendance code instead.');
        const camera = await navigator.mediaDevices.getUserMedia({ video: { facingMode: { ideal: 'environment' } }, audio: false });
        if (!popup.open || busy || reading || document.visibilityState === 'hidden') {
          camera.getTracks().forEach(track => track.stop());
          message.textContent = 'Start the camera to scan an attendance QR.';
          return;
        }
        stream = camera;
        video.srcObject = camera;
        await video.play();
        if (stream !== camera || !popup.open) return;
        frame.classList.add('is-running');
        message.textContent = 'Position the QR inside the camera view.';
        frameRequest = requestAnimationFrame(readFrame);
      } catch (failure) {
        releaseCamera();
        if (!popup.open || busy || reading) return;
        message.textContent = 'Camera unavailable.';
        if (failure.name === 'NotAllowedError') {
          error.textContent = 'Camera permission was denied. Allow camera access, select a QR image, or enter its attendance code.';
        } else if (failure.name === 'NotFoundError') {
          error.textContent = 'No camera was found. Select a QR image or enter its attendance code.';
        } else {
          error.textContent = failure.message || 'The camera could not start. Select a QR image or enter its attendance code.';
        }
      } finally {
        opening = false;
        syncControls();
      }
    }

    const canvas = E('canvas');
    const context = canvas.getContext('2d', { willReadFrequently: true });

    function readQR(source, width, height, limit) {
      if (!width || !height) return null;
      if (!context || !window.jsQR) throw new Error('The QR reader is unavailable. Enter the attendance code instead.');
      const scale = Math.min(1, limit / Math.max(width, height));
      canvas.width = Math.max(1, Math.round(width * scale));
      canvas.height = Math.max(1, Math.round(height * scale));
      try {
        context.drawImage(source, 0, 0, canvas.width, canvas.height);
        return window.jsQR(context.getImageData(0, 0, canvas.width, canvas.height).data, canvas.width, canvas.height)?.data;
      } finally {
        context.clearRect(0, 0, canvas.width, canvas.height);
      }
    }

    function readFrame(at) {
      if (!stream || !popup.open) return;
      if (at - lastFrame >= 180 && video.readyState >= 2) {
        lastFrame = at;
        try {
          const token = readQR(video, video.videoWidth, video.videoHeight, 800);
          if (token) {
            verify(token);
            return;
          }
        } catch (failure) {
          stopCamera();
          error.textContent = failure.message;
          return;
        }
      }
      frameRequest = requestAnimationFrame(readFrame);
    }

    async function readImage() {
      const file = upload.input.files[0];
      upload.input.value = '';
      if (!file || busy || reading) return;
      if (file.size > 10 * 1024 * 1024) {
        error.textContent = 'Choose an image up to 10 MB.';
        return;
      }
      reading = true;
      releaseCamera();
      error.textContent = '';
      message.textContent = 'Reading QR image…';
      let token;
      try {
        const bitmap = await createImageBitmap(file);
        try {
          if (!popup.open) return;
          token = readQR(bitmap, bitmap.width, bitmap.height, 1600);
        } finally {
          bitmap.close();
        }
        if (!token) throw new Error('No QR was found. Choose a clear image or enter the attendance code.');
      } catch (failure) {
        error.textContent = failure.message || 'This image could not be read.';
        message.textContent = 'Try another image or start the camera.';
      } finally {
        reading = false;
        syncControls();
      }
      if (token) verify(token);
    }

    async function verify(text) {
      if (busy || reading || !popup.open) return;
      const token = tokenFrom(text);
      if (!token) {
        error.textContent = 'Enter an attendance code.';
        return;
      }
      busy = true;
      releaseCamera();
      error.textContent = '';
      message.textContent = 'Recording attendance…';
      try {
        const record = await api.post(`${apiRoot}/scan`, { token });
        if (popup.open) {
          manual.input.value = '';
          popup.close();
          const content = A(E('div', null, 'attendance-success'), icon('check2-circle'),
            E('h3', record.checkOutAt ? 'Check-out recorded' : 'Check-in recorded'),
            E('p', record.studentName), E('p', timestamp(record.checkOutAt || record.checkInAt)));
          dialog('Attendance recorded', content);
        }
        refresh();
      } catch (failure) {
        error.textContent = failure.message;
        message.textContent = 'Scan again, select a QR image, or enter a code.';
        if (failure.status === 409 || failure.code === 'conflict') refresh();
      } finally {
        busy = false;
        syncControls();
      }
    }

    popup.addEventListener('close', () => {
      releaseCamera();
      manual.input.value = '';
    }, { once: true });
    const signal = cleanupSignalFor(popup);
    window.addEventListener('pagehide', releaseCamera, { signal });
    document.addEventListener('visibilitychange', () => {
      if (document.visibilityState === 'hidden' && stream) stopCamera();
    }, { signal });
    // Opened from a QR link: record it straight away. (A click handler passes an event, not a code.)
    if (typeof initialCode === 'string') verify(initialCode);
  }

  function formDialog(title, form, submitLabel, submitRequest, feedback) {
    const error = alert();
    const submit = E('button', submitLabel, 'cycle-button is-primary');
    submit.type = 'submit';
    form.append(error, submit);
    const popup = dialog(title, form);
    form.addEventListener('submit', async event => {
      event.preventDefault();
      if (submit.disabled) return;
      submit.disabled = true;
      error.textContent = '';
      try {
        await submitRequest();
        form.dataset.committed = 'true';
        if (popup.open) popup.close();
        ui.say(feedback);
        refresh();
      } catch (failure) {
        error.textContent = failure.message;
        if (failure.status === 409 || failure.code === 'conflict') refresh();
      } finally {
        submit.disabled = false;
      }
    });
  }

  function correction(placement, record) {
    const form = E('form', null, 'cycle-form');
    const date = field('Attendance date', record?.trainingDate || dateFilter.input.value || today(), 'date');
    date.input.required = true;
    date.input.min = placement.startDate;
    date.input.max = today();
    date.input.readOnly = Boolean(record);
    const status = select('Attendance status', statuses, record?.status || 'Present');
    const reason = field('Reason for this entry', '', 'textarea');
    reason.input.required = true;
    reason.input.maxLength = 1000;
    form.append(E('p', placement.studentName));
    if (record?.openRequest) {
      form.append(E('h3', 'Student correction request'), E('p', record.openRequest.reason));
    }
    form.append(date.wrap, status.wrap, reason.wrap);
    formDialog('Record or correct attendance', form, 'Save attendance entry', () => api.post(`${apiRoot}/corrections`, {
      placementId: placement.placementId, date: date.input.value, status: status.input.value, reason: reason.input.value.trim()
    }), 'Attendance entry saved.');
  }

  function requestCorrection(record) {
    const form = E('form', null, 'cycle-form');
    const reason = field('What should the company review?', '', 'textarea');
    reason.input.required = true;
    reason.input.maxLength = 1000;
    form.append(E('p', `${record.trainingDate} · ${record.status}`), reason.wrap);
    formDialog('Report attendance mistake', form, 'Send correction request', () =>
      api.post(`${apiRoot}/records/${record.recordId}/correction-request`, { reason: reason.input.value.trim() }),
    'Correction request recorded.');
  }

  function detail(placement, record) {
    const body = E('div', null, 'attendance-record-detail');
    body.append(E('h3', record.studentName), E('p', `${record.trainingDate} · ${record.status}`),
      E('p', `Check-in ${time(record.checkInAt)} · Check-out ${time(record.checkOutAt)}`));
    if (record.correctedAt) {
      body.append(E('h3', 'Latest company correction'), E('p', timestamp(record.correctedAt)), E('p', record.correctionReason));
    }
    if (record.openRequest) {
      body.append(E('h3', 'Correction request awaiting company review'), E('p', timestamp(record.openRequest.requestedAt)),
        E('p', record.openRequest.reason));
    }
    const popup = dialog('Attendance record', body);
    if (company && placement.status === 'Active') body.append(B('Correct this entry', () => {
      popup.close();
      correction(placement, record);
    }));
    if (student && !record.openRequest) body.append(B('Report a mistake', () => {
      popup.close();
      requestCorrection(record);
    }));
  }

  function attendanceTable(columns, rows) {
    const table = E('table', null, 'attendance-table');
    const header = E('tr');
    columns.forEach(name => {
      const th = E('th', name);
      th.scope = 'col';
      header.append(th);
    });
    const body = E('tbody');
    rows.forEach(values => {
      const row = E('tr');
      values.forEach((value, index) => {
        const cell = E('td');
        cell.dataset.label = columns[index];
        cell.append(value);
        row.append(cell);
      });
      body.append(row);
    });
    table.append(A(E('thead'), header), body);
    return A(E('div', null, 'attendance-table-wrap'), table);
  }

  function drawStudent() {
    const placement = placements.find(item => item.status === 'Active');
    const date = today();
    const records = placements.flatMap(item => recordsByPlacement.get(item.placementId))
      .sort((a, b) => b.trainingDate.localeCompare(a.trainingDate));
    // Keep today's recorded attendance visible after the placement ends. QR actions still require an active placement.
    const record = placement
      ? recordsByPlacement.get(placement.placementId)?.find(item => item.trainingDate === date)
      : records.find(item => item.trainingDate === date);
    const summary = A(E('section', null, 'attendance-today'), E('h3', `Today · ${date}`),
      E('strong', describe(record), 'attendance-today-status'));
    const times = E('dl', null, 'attendance-times');
    times.append(A(E('div'), E('dt', 'Check-in'), E('dd', time(record?.checkInAt))),
      A(E('div'), E('dt', 'Check-out'), E('dd', time(record?.checkOutAt))));
    summary.append(times);
    view.replaceChildren(summary);

    if (!placement) view.append(E('p', 'QR attendance is available during an active placement.', 'attendance-empty'));
    else if (record?.checkOutAt) view.append(E('p', 'Your check-in and check-out are recorded for today.', 'attendance-empty'));
    else {
      const action = record?.checkInAt ? 'CheckOut' : 'CheckIn';
      const personal = A(E('section', null, 'attendance-method'), icon('qr-code'), E('h3', 'Show my QR'),
        E('p', 'Show your individual QR to your host company for staff to scan.'), B(`Show ${actionLabel(action)} QR`,
          () => showCode(`My ${actionLabel(action)} QR`, 'Show this QR to your host company for staff to scan.',
            () => api.post(`${apiRoot}/my-code`, { action }))));
      const shared = A(E('section', null, 'attendance-method'), icon('camera'), E('h3', 'Scan company QR'),
        E('p', 'Scan the shared QR displayed by your company.'), B('Scan company QR', scanner, true));
      view.append(A(E('div', null, 'attendance-methods'), personal, shared));
    }

    view.append(E('h3', 'Attendance history', 'attendance-history-heading'));
    if (!records.length) {
      view.append(E('p', 'No attendance has been recorded yet.', 'attendance-empty'));
      return;
    }
    view.append(attendanceTable(['Date', 'Company', 'Status', 'Check-in', 'Check-out', 'Details'], records.map(item => {
      const owner = placements.find(candidate => candidate.placementId === item.placementId);
      return [item.trainingDate, owner.companyName, statusCell(item), time(item.checkInAt), time(item.checkOutAt),
        B('View record', () => detail(owner, item))];
    })));
  }

  function statusCell(record) {
    const cell = E('div');
    const label = E('span', describe(record), 'attendance-state');
    label.dataset.state = record?.status || 'Not recorded';
    cell.append(label);
    if (record?.openRequest) cell.append(E('small', 'Correction requested'));
    return cell;
  }

  function showRoster() {
    selectedId = null;
    placements = [];
    recordsByPlacement.clear();
    loadError.textContent = '';
    heading.querySelector('p').textContent = 'Choose a student to review their attendance and correction requests.';
    studentHeader.replaceChildren(A(E('h3'), E('span', 'Assigned students'), rosterCount), search.wrap);
    drawRoster();
  }

  function initials(person) {
    const letters = person.name.trim().split(/\s+/).slice(0, 2).map(word => word.charAt(0)).join('');
    const avatar = E('span', letters.toUpperCase(), 'attendance-initials');
    avatar.setAttribute('aria-hidden', 'true');
    return avatar;
  }

  function drawRoster() {
    const query = search.input.value.trim().toLowerCase();
    const matches = roster.filter(person => [person.name, person.studentNumber, person.placement?.companyName]
      .some(value => value?.toLowerCase().includes(query)));
    rosterCount.textContent = query ? matches.length + ' of ' + roster.length : String(roster.length);
    if (!matches.length) {
      view.replaceChildren(E('p', roster.length ? 'No students match your search.' : 'No students are assigned to you.', 'attendance-empty'));
      return;
    }
    const list = E('ul', null, 'attendance-roster');
    for (const person of matches) {
      const button = B('', () => {
        selectedId = person.studentId;
        dateFilter.input.value = '';
        recordFilter.input.value = 'All';
        refresh();
      });
      button.className = 'attendance-person';
      button.dataset.studentId = person.studentId;
      const placement = person.placement;
      const state = E('span', placement?.status || 'No placement', 'attendance-placement-state');
      if (placement) state.dataset.state = placement.status;
      button.append(initials(person), A(E('span', null, 'attendance-name'), E('strong', person.name), E('small', person.studentNumber)),
        E('span', placement?.companyName || '', 'attendance-host'), state,
        A(E('span', null, 'attendance-open-log'), E('span', 'View log'), icon('chevron-right')));
      list.append(A(E('li'), button));
    }
    const labels = A(E('div', null, 'attendance-columns'), E('span', 'Student'), E('span', 'Latest host'), E('span', 'Placement'));
    labels.setAttribute('aria-hidden', 'true');
    view.replaceChildren(A(E('div', null, 'attendance-directory'), labels, list));
  }

  function showLog(person, placementCount) {
    const back = B('All students', () => {
      showRoster();
      view.querySelector(`[data-student-id="${person.studentId}"]`)?.focus();
    });
    back.prepend(icon('arrow-left'));
    heading.querySelector('p').textContent = 'Attendance log across all placements. Times are shown in Amman time.';
    const title = A(E('h3'), initials(person), A(E('span', null, 'attendance-name'), E('strong', person.name), E('small', person.studentNumber)));
    title.tabIndex = -1;
    studentHeader.replaceChildren(back, title);
    title.focus();
    if (!placementCount) {
      view.replaceChildren(E('p', 'This student has no placements yet.', 'attendance-empty'));
    } else if (placements.length) {
      const records = Array.from(recordsByPlacement.values()).flat();
      const totals = E('dl', null, 'attendance-totals');
      totals.setAttribute('aria-label', 'All loaded records before filtering');
      for (const label of ['All records', ...statuses]) {
        const count = label === 'All records' ? records.length : records.filter(row => row.status === label).length;
        totals.append(A(E('div'), E('dt', label), E('dd', String(count))));
      }
      studentHeader.append(totals, supervisorFilters);
      drawStaff();
    }
  }

  function drawStaff() {
    if (loadFailed) return;
    if (supervisor && !selectedId) return drawRoster();
    const date = dateFilter.input.value;
    const query = search.input.value.trim().toLowerCase();
    const filter = recordFilter.input.value;
    const rows = [];
    for (const placement of placements) {
      if (!supervisor && !placement.studentName.toLowerCase().includes(query)) continue;
      const history = recordsByPlacement.get(placement.placementId);
      if (!date) {
        history.forEach(record => rows.push({ placement, record }));
        continue;
      }
      const record = history.find(item => item.trainingDate === date);
      if (record || placement.status === 'Active' && placement.startDate <= date) rows.push({ placement, record });
    }
    const matches = rows.filter(({ record }) => filter === 'All' || describe(record) === filter
      || record?.status === filter || filter === 'Correction requested' && record?.openRequest);
    matches.sort((a, b) => (b.record?.trainingDate || '').localeCompare(a.record?.trainingDate || ''));
    view.replaceChildren();
    if (!matches.length) {
      const message = supervisor && !date && filter === 'All' ? 'No attendance has been recorded yet.'
        : supervisor && !date && filter === 'Not recorded' ? 'Choose a date to check for missing entries.'
        : 'No attendance entries match these filters.';
      view.append(E('p', message, 'attendance-empty'));
      return;
    }

    const columns = company
      ? ['Date', 'Student', 'Status', 'Check-in', 'Check-out', 'Actions']
      : supervisor ? ['Date', 'Placement', 'Status', 'Check-in', 'Check-out', 'Details']
      : ['Date', 'Student', 'Company', 'Status', 'Check-in', 'Check-out', 'Details'];
    view.append(attendanceTable(columns, matches.map(({ placement, record }) => {
      const controls = E('div', null, 'attendance-actions');
      if (record) controls.append(B('View record', () => detail(placement, record)));
      if (company && placement.status === 'Active') {
        controls.append(B(record ? 'Correct entry' : 'Record attendance', () => correction(placement, record)));
      }
      if (!controls.childNodes.length) controls.textContent = 'No record';
      const cells = [record?.trainingDate || date];
      if (supervisor) cells.push(A(E('div'), E('strong', placement.companyName), E('small', placement.roleTitle)));
      else {
        cells.push(record?.studentName || placement.studentName);
        if (!company) cells.push(placement.companyName);
      }
      return [...cells, statusCell(record), time(record?.checkInAt), time(record?.checkOutAt), controls];
    })));
  }

  window.addEventListener('pagehide', () => clearTimeout(expiryTimer));
  window.addEventListener('pageshow', event => {
    if (event.persisted && panel.classList.contains('is-active')) refresh();
  });
  const linkedCode = location.hash.startsWith('#code=') ? tokenFrom(location.hash) : '';
  if (linkedCode) {
    // Remove the code from the address bar and history before doing anything else, then record it.
    history.replaceState(null, '', '#tab-attendance');
    open();
    if (company || student) scanner(linkedCode);
  } else if (location.hash === '#tab-attendance') open();
});
