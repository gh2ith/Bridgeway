/* Profile markup for the student workspace's embedded view. */
(() => {
  'use strict';
  window.BridgewayStudentProfileContent = () => {
    const template = document.createElement('template');
    template.innerHTML = `
    <div id="student-profile-details" class="pf pf-split student-pf">
      <aside class="pf-head" id="profileIdentity" aria-label="Student identity">
        <div class="pf-avatar" aria-hidden="true"></div>
        <div class="pf-id">
          <h2></h2>
          <p class="pf-sub" id="profileIdentityStudy"></p>
          <span class="pf-badge"><i class="bi bi-mortarboard" aria-hidden="true"></i> Student</span>
        </div>
        <ul class="pf-chips" aria-label="Student details">
          <li id="profileChipNumber" hidden><i class="bi bi-person-badge" aria-hidden="true"></i><span></span></li>
          <li id="profileChipEmail" hidden><i class="bi bi-envelope" aria-hidden="true"></i><span></span></li>
          <li id="profileChipPhone" hidden><i class="bi bi-telephone" aria-hidden="true"></i><span></span></li>
        </ul>
        <div class="pf-block" data-pf-progress hidden>
          <span data-pf-check="#profileDisplayName">Display name</span>
          <span data-pf-check="#profilePhone">Mobile number</span>
          <span data-pf-check="#profileBio" data-pf-add="Add a professional summary">Professional summary</span>
          <span data-pf-check="#profileSkills" data-pf-add="Add your skills">Skills</span>
          <span data-pf-check="#removeStudentCv" data-pf-check-visible data-pf-add="Choose your CV">CV</span>
        </div>
        <section class="pf-block" id="profileAcademic" aria-labelledby="profileAcademicTitle" hidden>
          <h3 id="profileAcademicTitle">Academic record</h3>
          <p>From your college. Read-only.</p>
          <dl class="pf-facts">
            <div><dt>Faculty</dt><dd id="profileFaculty"></dd></div>
            <div><dt>Department</dt><dd id="profileDept"></dd></div>
            <div><dt>Cumulative GPA</dt><dd id="profileGpa"></dd></div>
            <div><dt>Study year</dt><dd id="profileStudyYear"></dd></div>
          </dl>
        </section>
      </aside>

      <div class="pf-main">
      <form id="studentProfileForm" class="pf-form" aria-label="Student profile">
        <section class="pf-section" id="profilePersonal" data-pf-edit data-pf-icon="bi-person" aria-labelledby="profilePersonalTitle">
          <header><h2 id="profilePersonalTitle">Personal details</h2><p>Your contact details and the introduction companies read with your applications.</p></header>
          <div class="pf-body pf-fields">
            <div class="bw-form-group">
              <label class="bw-form-label" for="profileFullName">Full name <span class="pf-note">Read-only</span></label>
              <input type="text" id="profileFullName" class="bw-input" autocomplete="name" readonly>
            </div>
            <div class="bw-form-group">
              <label class="bw-form-label" for="profileDisplayName">Display name</label>
              <input type="text" id="profileDisplayName" class="bw-input" autocomplete="nickname" maxlength="160" disabled>
            </div>
            <div class="bw-form-group">
              <label class="bw-form-label" for="profileEmail">Institutional email <span class="pf-note">Read-only</span></label>
              <input type="email" id="profileEmail" class="bw-input" readonly autocomplete="email">
            </div>
            <div class="bw-form-group">
              <label class="bw-form-label" for="profilePhone">Mobile number</label>
              <input type="tel" id="profilePhone" class="bw-input" autocomplete="tel" disabled>
            </div>
            <div class="bw-form-group pf-wide">
              <label class="bw-form-label" for="profileBio">Professional summary</label>
              <p class="pf-help" id="profileBioHelp">A short introduction included on your company applications.</p>
              <textarea id="profileBio" class="bw-textarea" aria-describedby="profileBioHelp" maxlength="3000" disabled></textarea>
            </div>
          </div>
        </section>

        <section class="pf-section" id="profileSkillsPanel" data-pf-edit data-pf-icon="bi-stars" aria-labelledby="profileSkillsTitle">
          <header><h2 id="profileSkillsTitle">Skills</h2><p>Copied into each application when you submit it.</p></header>
          <div class="pf-body pf-fields">
            <div class="bw-form-group pf-wide">
              <label class="bw-form-label" for="profileSkills">My skills</label>
              <p class="pf-help" id="profileSkillsHelp">One skill per line, up to 20.</p>
              <textarea id="profileSkills" class="bw-textarea" rows="5" aria-describedby="profileSkillsHelp" data-pf-view="tags" disabled></textarea>
            </div>
          </div>
        </section>

        <div class="pf-bar">
          <div class="pf-bar-status">
            <small id="studentProfileStatus" role="status">Loading your profile…</small>
            <button type="button" id="reloadStudentProfile" class="bw-tag-btn" hidden>Load latest profile</button>
          </div>
          <div class="pf-bar-actions">
            <a href="/Student/Dashboard" class="profile-cancel">Cancel</a>
            <button type="submit" class="company-primary" disabled>Save changes</button>
          </div>
        </div>
      </form>

      <section class="pf-section student-cv" id="student-cv" data-pf-icon="bi-file-earmark-text" aria-labelledby="studentCvTitle">
        <header><h2 id="studentCvTitle">CV</h2><p>Saved on its own, separate from the details above.</p></header>
        <div class="pf-body">
          <div class="cv-upload-area">
            <i class="bi bi-file-earmark-arrow-up" aria-hidden="true"></i>
            <label class="bw-form-label" for="studentCvFile">Select your CV</label>
            <span>PDF, DOC or DOCX · Up to 5 MB</span>
            <input type="file" id="studentCvFile" accept=".pdf,.doc,.docx" disabled aria-describedby="studentCvHelp studentCvStatus">
          </div>
          <div class="student-cv-file"><p id="studentCvStatus" role="status">Loading CV details…</p><button type="button" class="bw-tag-btn" id="removeStudentCv" data-confirmation="custom" hidden>Remove CV</button></div>
          <p id="studentCvHelp" class="pf-help">Bridgeway reads your CV to recommend internships. It saves file details and a matching index, then discards the document. Use selectable text.</p>
          <p id="studentCvFeedback" role="status"></p>
          <button type="button" id="retryStudentCv" class="bw-tag-btn" hidden>Retry CV selection</button>
        </div>
      </section>

      <section class="pf-section" id="profileSecurity" data-pf-icon="bi-shield-lock"></section>
      </div>
    </div>
    `;
    return template.content.firstElementChild;
  };
})();
