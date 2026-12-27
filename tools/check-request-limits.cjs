'use strict';
// Run after dotnet build -c Release. Only loopback test servers are used.
const { test } = require('node:test');
const assert = require('node:assert/strict');
const http = require('node:http');
const { spawn } = require('node:child_process');
const path = require('node:path');
const { once } = require('node:events');

test('Bridgeway request limits, recovery pages and cancellation', {timeout: 30000}, async t => {
  let contacted = false;
  const slow = http.createServer(req => { contacted = true; req.resume(); });
  slow.listen(0, '127.0.0.1');
  await once(slow, 'listening');
  t.after(() => { slow.closeAllConnections(); slow.close(); });
  const child = spawn('dotnet', ['bin/Release/net10.0/Bridgeway.Web.dll', '--urls', 'http://127.0.0.1:0'], {
    cwd: path.resolve(__dirname, '../src/Bridgeway.Web'), windowsHide: true,
    env: { ...process.env, ASPNETCORE_ENVIRONMENT:'Development', DOTNET_ENVIRONMENT:'Development',
      ConnectionStrings__BridgewayApp:'Server=tcp:127.0.0.1,1;Connect Timeout=1;Integrated Security=true',
      Clerk__Enabled:'false', Maintenance__Enabled:'false', LocalLlm__Enabled:'true', LocalLlm__StartScript:'',
      LocalLlm__BaseUrl:'http://127.0.0.1:' + slow.address().port + '/v1', LocalLlm__Model:'test',
      RequestLimits__TimeoutSeconds__Chat:'1', RequestLimits__PerMinute__Chat:'1',
      RequestLimits__PerMinute__Upload:'1', RequestLimits__PerMinute__Report:'1',
      RequestLimits__PerMinute__Verification:'1', RequestLimits__PerMinute__Login:'1',
      RequestLimits__PerMinute__Pages:'8', RequestLimits__PerMinute__Api:'14' }
  });
  t.after(() => child.kill());
  child.stderr.pipe(process.stderr);
  const base = await new Promise((resolve,reject) => {
    child.on('error',reject);
    child.on('exit', code => reject(new Error('App exited before startup: '+code)));
    child.stdout.on('data', chunk => {
      const url = /Now listening on: (http:\/\/127\.0\.0\.1:\d+)/.exec(chunk.toString());
      if (url) resolve(url[1]);
    });
  });
  const request = (url,method='GET') => fetch(base+url,{method,redirect:'manual'});
  async function limited(url, method='GET', page=false) {
    const response = await request(url,method);
    assert.equal(response.status,429,url);
    assert.ok(Number(response.headers.get('retry-after')) > 0,url);
    if(page) assert.match(await response.text(), /<h1>Too many requests<\/h1>/);
    else assert.equal((await response.json()).code,'rate_limited');
  }
  const home = await request('/');
  const csrf = /name="request-verification-token" content="([^"]+)"/.exec(await home.text())[1];
  const cookie = home.headers.getSetCookie().map(value=>value.split(';')[0]).join('; ');
  const start = Date.now();
  const response = await fetch(base+'/api/chat', {method:'POST',
    headers:{cookie,RequestVerificationToken:csrf,'Content-Type':'application/json'},
    body:JSON.stringify([{role:'user',content:'timeout check'}])});
  assert.ok(contacted);
  assert.ok(Date.now() - start < 5000, 'cancellation should finish promptly');
  assert.equal(response.status,504);
  assert.equal((await response.json()).code,'timeout');
  await limited('/api/chat','POST');
  const guid = '11111111-1111-1111-1111-111111111111';
  assert.equal((await request('/api/profile/cv','PUT')).status,401);
  await limited('/api/tasks/'+guid+'/submissions','POST');
  assert.equal((await request('/api/tickets/export')).status,401);
  await limited('/api/weeks/'+guid+'/report','POST');
  assert.equal((await request('/api/notifications')).status,401);
  // Rejected endpoint policies may also consume global permits. Drain the remaining
  // budget and verify that a different endpoint shares it.
  for(let i=0;i<14;i++){
    const result=await request('/api/notifications');
    if(result.status===429) break;
    assert.equal(result.status,401);
  }
  await limited('/api/dashboard/insights');
  // Empty form posts test the limiter without sending any credentials.
  assert.equal((await request('/Account/Login?handler=SignIn','POST')).status,400);
  await limited('/Account/Login?handler=SignIn','POST');
  assert.equal((await request('/verify')).status,200);
  await limited('/verify/invalid', 'GET', true);
  assert.equal((await request('/Account/Login')).status,200);
  for(let i=0;i<8;i++){
    const result=await request('/');
    if(result.status===429) break;
    assert.equal(result.status,200);
  }
  await limited('/', 'GET', true);
  assert.equal((await request('/shared/js/api.js')).status,200);
  assert.equal((await request('/page-assets/not-found/not-found.css')).status,200);
});
