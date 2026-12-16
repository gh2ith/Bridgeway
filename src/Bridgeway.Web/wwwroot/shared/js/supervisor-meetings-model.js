/* Server transport and Amman date conversion for the meetings workspace. */
(() => {
  'use strict';
  const api = window.BridgewayApi;
  const supervisor = '/api/supervisor/meetings';
  const ammanOffset = 3 * 60 * 60000;
  const timestamp = value => Date.parse(/(?:Z|[+-]\d\d:\d\d)$/i.test(value) ? value : value + 'Z');
  const toAmman = value => new Date(timestamp(value) + ammanOffset).toISOString().slice(0, 16);
  const toUtc = value => new Date(Date.parse(value + '+03:00')).toISOString();
  const meetingPath = meeting => supervisor + '/' + encodeURIComponent(meeting.meetingId);

  window.BridgewaySupervisorMeetings = {
    timestamp, toAmman, toUtc,
    list: isSupervisor => api.get(isSupervisor ? supervisor : '/api/meetings/mine'),
    roster: async () => {
      const placements = await api.get('/api/placements');
      return [...new Map(placements.map(row => [row.studentId, row])).values()];
    },
    save: (meeting, studentId, details) => meeting
      ? api.put(meetingPath(meeting), { rowVersion: meeting.rowVersion, details })
      : api.post(supervisor, { studentId, details }),
    transition: (meeting, action) => api.put(meetingPath(meeting) + '/' + action, { rowVersion: meeting.rowVersion }),
    respond: (meeting, response, alternativeStartsAt = null, note = null) =>
      api.put('/api/meetings/' + encodeURIComponent(meeting.meetingId) + '/response',
        { rowVersion: meeting.rowVersion, response, alternativeStartsAt, note })
  };
})();
