(() => {
  'use strict';
  const api = window.BridgewayApi;
  const root = document.getElementById('platform-courses');
  const find = selector => root.querySelector(selector);
  const rows = find('#courseRows');
  const notice = find('#catalogNotice');
  const editor = find('#courseEditor');
  const topics = find('#courseTopics');
  const endpoint = '/api/courses';

  function el(tag, text, className) {
    const node = document.createElement(tag);
    if (text != null) node.textContent = text;
    if (className) node.className = className;
    return node;
  }
  function action(label, run) {
    const button = el('button', label, 'cycle-button');
    button.type = 'button';
    button.onclick = run;
    return button;
  }
  async function load(message = '') {
    notice.textContent = 'Loading courses…';
    try {
      const courses = await api.get(endpoint);
      rows.replaceChildren();
      for (const course of courses) {
        const row = el('article');
        const info = el('div');
        info.append(el('h3', course.title), el('p', course.category + ' · ' + course.topics.length + (course.topics.length === 1 ? ' topic' : ' topics')));
        const price = course.price === null ? 'Price pending' : course.price === 0 ? 'Free' : course.price.toLocaleString('en', { minimumFractionDigits: Number.isInteger(course.price) ? 0 : 2, maximumFractionDigits: 3 }) + ' JOD';
        const actions = el('div', null, 'catalog-actions');
        const drop = action('Delete', () => remove(course));
        drop.classList.add('catalog-delete');
        for (const [button, verb] of [[actions.appendChild(action('Edit', () => edit(course))), 'Edit '], [actions.appendChild(drop), 'Delete ']])
          button.setAttribute('aria-label', verb + course.title);
        row.append(info, el('span', course.status, 'catalog-' + course.status), el('strong', price), actions);
        rows.append(row);
      }
      notice.textContent = message || (courses.length ? '' : 'No courses yet. Add your first course to get started.');
    } catch (error) {
      notice.replaceChildren(error.message, action('Retry', () => load()));
    }
  }
  function topic(data = {}) {
    const group = el('fieldset');
    const title = el('input');
    title.required = true;
    title.maxLength = 160;
    title.placeholder = 'Topic title';
    title.setAttribute('aria-label', 'Topic title');
    title.value = data.title || '';
    const description = el('textarea');
    description.placeholder = 'What students will learn (optional)';
    description.setAttribute('aria-label', 'Topic description');
    description.maxLength = 2000;
    description.value = data.description || '';
    const content = el('textarea');
    content.placeholder = 'Lesson content and practice exercise (required)';
    content.setAttribute('aria-label', 'Lesson content');
    content.required = true;
    content.maxLength = 20000;
    content.rows = 6;
    content.value = data.content || '';
    const video = el('input');
    video.type = 'url';
    video.placeholder = 'YouTube video URL';
    video.setAttribute('aria-label', 'YouTube video URL');
    video.maxLength = 500;
    video.value = data.videoUrl || '';
    const drop = action('Remove', () => {
      if (topics.childElementCount > 1) group.remove();
      else { title.value = description.value = content.value = video.value = ''; title.focus(); }
    });
    function labeled(text, input) {
      const label = el('label', text);
      label.append(input);
      return label;
    }
    group.append(labeled('Lesson title', title), drop, labeled('Public summary (optional)', description),
      labeled('Lesson content', content), labeled('YouTube link', video));
    topics.append(group);
    return title;
  }
  function open(dialog, save, message) {
    const form = dialog.querySelector('form');
    const error = form.querySelector('[role=alert]');
    error.textContent = '';
    form.onsubmit = async event => {
      event.preventDefault();
      const buttons = [...form.querySelectorAll('button')];
      buttons.forEach(b => b.disabled = true);
      dialog.oncancel = event => event.preventDefault();
      try {
        await save();
        dialog.close();
        await load(message);
      } catch (failure) { error.textContent = failure.message; }
      finally {
        buttons.forEach(b => b.disabled = false);
        dialog.oncancel = null;
      }
    };
    dialog.showModal();
    dialog.scrollTop = 0;
  }
  function edit(course) {
    const form = editor.querySelector('form');
    form.reset();
    find('#editorHeading').textContent = course ? 'Edit course' : 'Add course';
    if (course) for (const key of ['title','category','description','price','status'])
      form.elements.namedItem(key).value = course[key] ?? '';
    topics.replaceChildren();
    (course?.topics || [{}]).forEach(topic);
    open(editor, () => {
      const body = Object.fromEntries(new FormData(form));
      body.price = body.price === '' ? null : Number(body.price);
      body.revision = course?.revision || 0;
      body.topics = [...topics.children].map(group => ({
        title: group.querySelector('input').value, description: group.querySelector('textarea').value,
        content: group.querySelectorAll('textarea')[1].value, videoUrl: group.querySelector('input[type=url]').value
      }));
      return course ? api.put(endpoint + '/' + course.id, body) : api.post(endpoint, body);
    }, 'Course saved.');
  }
  function remove(course) {
    const dialog = find('#removeCourse');
    find('.delete-message').textContent = '“' + course.title + '” will be removed from sale. Enrolled students keep access to their lessons.';
    open(dialog, () => api.request('DELETE', endpoint + '/' + course.id + '?revision=' + course.revision), 'Course deleted.');
  }
  root.querySelectorAll('[data-cancel]').forEach(b => b.onclick = () => b.closest('dialog').close());
  find('#addCourse').onclick = () => edit();
  find('#addTopic').onclick = () => topic().focus();
  function refresh() { if (root.classList.contains('is-active')) load(); }
  new MutationObserver(refresh).observe(root, { attributes:true, attributeFilter:['class'] });
  refresh();
})();
