/* Client for the Bridgeway JSON API (/api/...). Writes send the page's antiforgery token. Entered work is never
   cleared here: on any failure the caller gets a readable message and keeps its form as it was. */
(() => {
  'use strict';

  const token = () => document.querySelector('meta[name="request-verification-token"]')?.content || '';

  function apiError(code, message, details, status) {
    const error = new Error(message);
    error.code = code;
    error.details = details;
    error.status = status;
    return error;
  }

  async function request(method, url, body) {
    const headers = { Accept: 'application/json' };
    if (body !== undefined) headers['Content-Type'] = 'application/json';
    if (method !== 'GET') headers.RequestVerificationToken = token();
    let response;
    try {
      response = await fetch(url, { method, headers, credentials: 'same-origin', body: body === undefined ? undefined : JSON.stringify(body) });
    } catch {
      throw apiError('unavailable', 'The server could not be reached. Your entries are still here; try again.');
    }
    let data = null;
    try { data = await response.json(); } catch { /* an empty or non-JSON reply is handled below */ }
    if (response.ok) return data;
    if (response.status === 403 && response.headers.get('X-Bridgeway-Account') === 'suspended') {
      window.location.replace('/account-suspended');
    }
    if (response.status === 401) {
      window.location.replace('/session-expired');
      throw apiError('forbidden', 'Your session ended. Sign in again.', undefined, 401);
    }
    throw apiError(data?.code || 'invalid', data?.message || data?.title || 'Something went wrong. Try again.', data?.details, response.status);
  }

  function pdfUpload(file) {
    if (!/\.pdf$/i.test(file.name) || (file.type && file.type !== 'application/pdf')) {
      return Promise.reject(new Error('Choose a PDF file.'));
    }
    if (!file.size || file.size > 1024 * 1024) {
      return Promise.reject(new Error('A PDF must be larger than 0 bytes and at most 1 MB.'));
    }
    return readFile(file, 'application/pdf');
  }

  // Company task files. The server checks the content again and decides the stored type.
  const taskFileTypes = '.pdf,.docx,.xlsx,.pptx,.png,.jpg,.jpeg,.txt,.csv,.zip';
  function taskFileProblem(file) {
    if (!taskFileTypes.split(',').some(type => file.name.toLowerCase().endsWith(type))) return file.name + ' is not an accepted file type.';
    if (!file.size) return file.name + ' is empty.';
    if (file.size > 1024 * 1024) return file.name + ' is larger than 1 MB.';
    return '';
  }
  const taskFileUpload = file => readFile(file, file.type || 'application/octet-stream');

  function readFile(file, mediaType) {
    return new Promise((resolve, reject) => {
      const reader = new FileReader();
      reader.addEventListener('error', () => reject(new Error(file.name + ' could not be read. Choose the file again.')));
      reader.addEventListener('load', () => resolve({
        fileName: file.name,
        mediaType,
        byteSize: file.size,
        content: reader.result.split(',', 2)[1]
      }));
      reader.readAsDataURL(file);
    });
  }

  // The signed-in person, as rendered by the server on every signed-in page.
  function user() {
    const meta = document.querySelector('meta[name="bridgeway-user"]');
    if (!meta) return null;
    return { role: meta.dataset.role || '', organizationId: meta.dataset.organization || '', name: meta.dataset.name || '', plusUntil: meta.dataset.plusUntil || '' };
  }

  window.BridgewayApi = {
    request,
    get: url => request('GET', url),
    post: (url, body) => request('POST', url, body ?? {}),
    put: (url, body) => request('PUT', url, body ?? {}),
    patch: (url, body) => request('PATCH', url, body ?? {}),
    pdfUpload,
    taskFileTypes,
    taskFileProblem,
    taskFileUpload,
    user
  };
})();
