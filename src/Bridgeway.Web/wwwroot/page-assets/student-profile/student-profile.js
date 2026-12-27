/* Server-backed editor shared by the profile page and the student workspace. */
(() => {
  'use strict';
  const endpoint = '/api/profile';
  const cvEndpoint = '/api/profile/cv';
  const initials = name => name.trim().split(/\s+/).slice(0, 2).map(word => word[0]).join('').toUpperCase();

  window.BridgewayMountStudentProfile = (root, {embedded = false} = {}) => {
    if (root.dataset.profileMounted) return;
    root.dataset.profileMounted = 'true';
    const api = window.BridgewayApi;
    const find = selector => root.querySelector(selector);
    const form = find('#studentProfileForm');
    const fields = {
      displayName: find('#profileDisplayName'),
      profilePhone: find('#profilePhone'),
      bio: find('#profileBio'),
      skills: find('#profileSkills')
    };
    const identity = find('#profileIdentity');
    const academic = find('#profileAcademic');
    const zone = find('.cv-upload-area');
    const cvInput = find('#studentCvFile');
    const removeCv = find('#removeStudentCv');
    const retryCv = find('#retryStudentCv');
    const cvFeedback = find('#studentCvFeedback');
    const status = find('#studentProfileStatus');
    const reload = find('#reloadStudentProfile');
    const save = form.querySelector('[type="submit"]');
    let profile;
    let busy = false;
    let needsReload = false;
    let pendingCv;

    root.classList.add('student-profile-studio');
    root.classList.toggle('student-profile-embedded', embedded);
    window.BridgewayAccountSecurity?.(find('#profileSecurity'));

    // Show a detail chip only when the record has a value.
    function chip(id, value) {
      const item = find(id);
      item.hidden = !value;
      item.querySelector('span').textContent = value || '';
    }

    function values(record) {
      return {
        displayName: record.displayName ?? '',
        profilePhone: record.profilePhone ?? record.phone ?? '',
        bio: record.bio ?? '',
        skills: (record.skills ?? []).join('\n')
      };
    }

    function renderCv(file) {
      find('#studentCvStatus').textContent = file
        ? `${file.fileName} · ${file.byteSize.toLocaleString()} bytes`
        : 'No CV selected.';
      if (file) find('#studentCvStatus').textContent += file.indexed
        ? ' · Used for matching' : ' · Select this CV again to include it in matches.';
      removeCv.hidden = !file;
      window.BridgewayKinetic?.cvState(zone, file);
    }

    function render(record, keepDraft = false) {
      const previous = profile && values(profile);
      const next = values(record);
      Object.entries(fields).forEach(([key, field]) => {
        if (!keepDraft || field.value === previous[key]) field.value = next[key];
      });
      profile = record;
      const name = record.fullName ?? '';
      identity.querySelector('h2').textContent = name;
      identity.querySelector('.pf-avatar').textContent = initials(name);
      find('#profileIdentityStudy').textContent = [record.department, record.faculty].filter(Boolean).join(', ');
      chip('#profileChipNumber', record.studentNumber ? 'Student ID ' + record.studentNumber : '');
      chip('#profileChipEmail', record.email);
      chip('#profileChipPhone', record.profilePhone ?? record.phone);
      find('#profileFullName').value = name;
      find('#profileEmail').value = record.email ?? '';
      const academicFields = {
        profileFaculty: record.faculty,
        profileDept: record.department,
        profileGpa: record.gpa,
        profileStudyYear: record.studyYear
      };
      for (const [id, value] of Object.entries(academicFields)) {
        const detail = find('#' + id);
        detail.textContent = value ?? '';
        detail.parentElement.hidden = detail.textContent === '';
      }
      academic.hidden = Object.values(academicFields).every(value => value == null || value === '');
      renderCv(record.cv);
    }

    function controls() {
      Object.values(fields).forEach(field => field.disabled = busy || !profile);
      save.disabled = cvInput.disabled = removeCv.disabled = retryCv.disabled = busy || !profile || needsReload;
      retryCv.hidden = !pendingCv;
      reload.disabled = busy;
      reload.hidden = !!profile && !needsReload;
      reload.textContent = profile ? 'Load latest profile' : 'Try again';
    }

    function conflict(message = '') {
      needsReload = true;
      status.textContent = message + 'Another change was saved. Load the latest profile to continue with your draft.';
    }

    async function run(action, feedback = status) {
      busy = true;
      controls();
      try {
        await action();
        return true;
      } catch (error) {
        feedback.textContent = error.message;
        if (error.status === 409) conflict(feedback === status ? error.message + ' ' : '');
        return false;
      } finally {
        busy = false;
        controls();
      }
    }

    async function load() {
      if (busy) return;
      const refreshing = !!profile;
      status.textContent = 'Loading your profile…';
      const loaded = await run(async () => {
        render(await api.get(endpoint), refreshing);
        needsReload = false;
        status.textContent = refreshing ? 'Latest profile loaded. Review your draft before saving.' : '';
      });
      if (loaded && !refreshing) window.BridgewayUX?.remember(form);
      if (!profile) find('#studentCvStatus').textContent = 'CV details unavailable.';
    }
    reload.addEventListener('click', load);

    form.addEventListener('submit', async event => {
      event.preventDefault();
      if (busy || !profile || needsReload) return;
      const draft = Object.fromEntries(Object.entries(fields).map(([key, field]) => [key, field.value]));
      if (draft.profilePhone === values(profile).profilePhone) draft.profilePhone = profile.profilePhone ?? '';
      draft.skills = draft.skills.split(/\r?\n/).map(skill => skill.trim()).filter(Boolean);
      status.textContent = 'Saving profile…';
      const saved = await run(async () => {
        render(await api.put(endpoint, {...draft, rowVersion: profile.rowVersion}));
        window.dispatchEvent(new Event('bridgeway:matching-changed'));
        status.textContent = 'Profile saved.';
      });
      if (saved) window.BridgewayUX?.remember(form);
    });

    async function changeCv(file) {
      if (busy || !profile || needsReload) return;
      cvFeedback.textContent = file ? 'Reading CV for matching…' : 'Removing CV…';
      pendingCv = file;
      await run(async () => {
        const content = file && await new Promise((resolve, reject) => {
          const reader = new FileReader();
          reader.onload = () => resolve(reader.result.split(',')[1]);
          reader.onerror = () => reject(new Error('Could not read the CV. Please select it again.'));
          reader.readAsDataURL(file);
        });
        const record = file ? await api.put(cvEndpoint, {
          fileName: file.name, byteSize: file.size, mediaType: file.type, content
        }) : await api.request('DELETE', cvEndpoint);
        pendingCv = null;
        if (JSON.stringify(values(record)) === JSON.stringify(values(profile))) {
          render(record, true);
        } else {
          // The CV write also advances the profile version. Keep the editor's
          // base version if another session changed the editable profile.
          renderCv(record.cv);
          conflict();
        }
        window.dispatchEvent(new Event('bridgeway:matching-changed'));
        cvFeedback.textContent = file ? 'CV saved for internship matching.' : 'CV removed.';
      }, cvFeedback);
    }

    function selectCv(file) {
      if (!file || busy || !profile || needsReload) return;
      cvInput.value = '';
      if (!file.size || file.size > 5 * 1024 * 1024 || !/\.(pdf|docx?)$/i.test(file.name)) {
        pendingCv = null;
        controls();
        cvFeedback.textContent = 'Choose a nonempty PDF, DOC or DOCX up to 5 MB.';
        return;
      }
      changeCv(file);
    }
    cvInput.addEventListener('change', () => selectCv(cvInput.files[0]));
    window.BridgewayKinetic?.cvDrop(zone, cvInput, selectCv);
    retryCv.addEventListener('click', () => changeCv(pendingCv));
    removeCv.addEventListener('click', async () => {
      if (await window.BridgewayUX.confirmAction({
        title: 'Remove CV selection?',
        message: 'This removes your CV from internship matching. Your saved skills will still be used.',
        action: 'Remove CV'
      })) changeCv(null);
    });
    load();
    window.BridgewayProfileView?.(root);
  };

  document.addEventListener('DOMContentLoaded', () => {
    if (document.documentElement.dataset.page !== 'student-profile') return;
    const main = document.querySelector('.bw-main-content');
    const name = window.BridgewayApi.user()?.name || 'Student';
    document.getElementById('portalAccountName').textContent = name;
    document.getElementById('portalInitials').textContent = initials(name);
    main.querySelector('.portal-notifications')?.remove();
    main.querySelector('.bw-page-header')?.remove();
    window.BridgewayStudentChrome(main, 'profile', id => location.assign('/Student/Dashboard#' + id));
    window.BridgewayMountStudentProfile(main);
    queueMicrotask(() => {
      document.querySelectorAll('a[href*="/Student/"]').forEach(link => {
        const url = new URL(link.href);
        url.searchParams.delete('student');
        link.href = url.href;
      });
    });
    const route = () => {
      if (location.hash === '#my-applications') location.replace('/Student/Dashboard#tab-applications');
      if (location.hash === '#student-cv') document.getElementById('student-cv').scrollIntoView({block: 'center'});
    };
    route();
    window.addEventListener('hashchange', route);
  });
})();
