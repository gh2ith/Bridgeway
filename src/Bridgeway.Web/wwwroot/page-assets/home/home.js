/* Bridgeway homepage.
 * One WebGL cloud of dots holds five shapes: cap, briefcase, 120 hour blocks, seal, bridge.
 * Scroll position picks the shape; the vertex shader blends between them. */
(() => {
  'use strict';
  const root = document.documentElement;
  const fx = !matchMedia('(prefers-reduced-motion: reduce)').matches;
  if (fx) root.classList.add('fx');
  const $ = s => document.querySelector(s), $$ = s => [...document.querySelectorAll(s)];
  const clamp = (v, a = 0, b = 1) => Math.min(b, Math.max(a, v));
  const smooth = (a, b, v) => { const t = clamp((v - a) / (b - a)); return t * t * (3 - 2 * t); };

  /* ---------- Page controls ---------- */
  const nav = $('.nav'), burger = $('#burger'), links = $('#links');
  const compactNav = matchMedia('(max-width: 1140px)');
  const menuOpen = () => nav.classList.contains('open');
  const setMenu = (open, returnFocus = false) => {
    open = compactNav.matches && open;
    nav.classList.toggle('open', open);
    links.inert = compactNav.matches && !open;
    burger.setAttribute('aria-expanded', String(open));
    burger.setAttribute('aria-label', open ? 'Close menu' : 'Open menu');
    if (open) links.querySelector('a')?.focus({ preventScroll: true });
    else if (returnFocus && compactNav.matches) burger.focus({ preventScroll: true });
  };
  setMenu(false);
  compactNav.addEventListener('change', () => {
    const focusWasInLinks = links.contains(document.activeElement);
    const focusWasOnBurger = document.activeElement === burger;
    setMenu(false, focusWasInLinks);
    if (!compactNav.matches && focusWasOnBurger) links.querySelector('a')?.focus();
  });
  burger.addEventListener('click', () => setMenu(!menuOpen(), menuOpen()));
  links.addEventListener('click', e => {
    const link = e.target.closest('a');
    if (!link || !menuOpen()) return;
    setMenu(false);
    const section = document.getElementById(link.hash.slice(1));
    if (section) {
      if (!section.hasAttribute('tabindex')) section.tabIndex = -1;
      section.focus({ preventScroll: true });
    } else burger.focus({ preventScroll: true });
  });
  nav.querySelector('.brand').addEventListener('click', () => { if (menuOpen()) setMenu(false); });
  addEventListener('keydown', e => {
    if (!menuOpen()) return;
    if (e.key === 'Escape') {
      e.preventDefault();
      setMenu(false, true);
    } else if (e.key === 'Tab') {
      const focusable = [...nav.querySelectorAll('a[href], button:not([disabled])')];
      const first = focusable[0], last = focusable[focusable.length - 1];
      const focused = document.activeElement;
      if (!nav.contains(focused) || focused === (e.shiftKey ? first : last)) {
        e.preventDefault();
        (e.shiftKey ? last : first)?.focus();
      }
    }
  });
  $('#theme').addEventListener('click', () => {
    const next = root.getAttribute('data-theme') === 'dark' ? 'light' : 'dark';
    root.setAttribute('data-theme', next);
    $('meta[name="theme-color"]').content = next === 'dark' ? '#0b1328' : '#1f56e0';
    try { localStorage.setItem('bridgeway-home-theme', next); } catch (e) { /* storage blocked */ }
  });
  // Internships that break the college's rules say why and move below the ones that fit.
  const weeksIn = $('#rule-weeks'), hoursIn = $('#rule-hours'), list = $('.jobs ul'), rows = $$('.jobs li');
  const check = () => {
    const weeks = +weeksIn.value, most = +hoursIn.value, before = rows.map(r => r.getBoundingClientRect().top);
    $('output[for="rule-weeks"]').textContent = weeks + ' weeks';
    $('output[for="rule-hours"]').textContent = most + ' hours';
    [weeksIn, hoursIn].forEach(i => i.style.setProperty('--v', (i.value - i.min) / (i.max - i.min)));
    rows.forEach(r => {
      const w = +r.dataset.weeks, h = +r.dataset.hours, short = w < weeks, over = h > most;
      r.classList.toggle('no', short || over);
      r.querySelector('.why').textContent = short ? `Runs ${w} weeks, your college needs ${weeks}` : over ? `${h} hours a week, your limit is ${most}` : `${w} weeks, ${h} hours a week`;
    });
    const fit = rows.filter(r => !r.classList.contains('no'));
    list.append(...fit, ...rows.filter(r => r.classList.contains('no')));
    $('.fits').textContent = `${fit.length} of ${rows.length} internships fit`;
    if (fx) rows.forEach((r, i) => { const d = before[i] - r.getBoundingClientRect().top; if (d) r.animate([{ transform: `translateY(${d}px)` }, { transform: 'none' }], { duration: 650, easing: 'cubic-bezier(.22,1,.36,1)' }); });
  };
  [weeksIn, hoursIn].forEach(i => i.addEventListener('input', check)); check();
  $('.rules').addEventListener('submit', e => e.preventDefault());
  // Colleges and companies ask about joining in the help chat, with the question already typed.
  $('[data-ask-join]')?.addEventListener('click', e => {
    $('#bw-chat-launch').click();
    const q = $('#bw-chat [name="question"]');
    if (q && !q.value) q.value = e.currentTarget.dataset.askJoin;
  });

  /* ---------- Headings and cards that play once ---------- */
  if (fx) {
    $$('[data-words]').forEach(h => {
      const words = h.textContent.trim().split(/\s+/);
      h.textContent = '';
      words.forEach((w, i) => {
        const o = document.createElement('span'), s = document.createElement('span');
        o.className = 'w'; s.textContent = w; s.style.setProperty('--i', i);
        o.append(s); h.append(o, ' ');
      });
    });
    const io = new IntersectionObserver(es => es.forEach(e => {
      if (e.isIntersecting) { e.target.classList.add('seen'); io.unobserve(e.target); }
    }), { threshold: .45 });
    $$('[data-words], .card, .jobs li, .join__grid > div').forEach(el => io.observe(el));
  }

  /* ---------- Example week in the hero: the company submits, the supervisor verifies, the hours count ---------- */
  const proof = $('.proof');
  if (proof) {
    const wk = $('.proof__wk'), num = $('.proof__num'), state = $('.proof__state'), label = $('.proof__state span'), segs = $$('.proof__weeks i');
    const show = (week, ok) => {
      const hours = (ok ? week : week - 1) * 15;
      wk.textContent = week;
      proof.classList.toggle('is-ok', ok);
      segs.forEach((s, i) => { s.classList.toggle('ok', i < week - 1 || (ok && i === week - 1)); s.classList.toggle('wait', !ok && i === week - 1); s.classList.toggle('now', i === week - 1); });
      const text = ok ? (week === 8 ? 'All 8 weeks verified' : 'Verified by your supervisor') : 'Submitted by the company';
      if (!fx) { label.textContent = text; num.textContent = hours; return; }
      state.classList.add('swap');
      setTimeout(() => { label.textContent = text; state.classList.remove('swap'); }, 250);
      const from = +num.textContent, start = performance.now();
      const count = now => { const k = smooth(0, 1, (now - start) / 900); num.textContent = Math.round(from + (hours - from) * k); if (k < 1) requestAnimationFrame(count); };
      requestAnimationFrame(count);
    };
    if (!fx) show(8, true);
    else {
      // Weeks 6 to 8 play in a loop while the hero is on screen and the tab is visible.
      const steps = [[6, false], [6, true], [7, false], [7, true], [8, false], [8, true]];
      let at = 0;
      show(...steps[0]);
      const tick = () => {
        if (!document.hidden && !$('.hero').classList.contains('gone')) { at = (at + 1) % steps.length; show(...steps[at]); }
        setTimeout(tick, at === steps.length - 1 ? 4200 : at % 2 ? 2600 : 1600);
      };
      setTimeout(tick, 2600);
    }
  }

  /* ---------- Gliding scroll (mouse wheel only; touch, keys and links stay native) ---------- */
  const glide = { to: 0, on: false };
  if (fx) addEventListener('wheel', e => {
    if (e.defaultPrevented || e.ctrlKey || e.shiftKey || !e.cancelable || Math.abs(e.deltaX) > Math.abs(e.deltaY) || e.target.closest('dialog, .nav.open')) return;
    e.preventDefault();
    if (!glide.on) { glide.to = scrollY; glide.on = true; }
    glide.to = clamp(glide.to + e.deltaY * (e.deltaMode === 1 ? 32 : e.deltaMode === 2 ? innerHeight : 1), 0, root.scrollHeight - innerHeight);
  }, { passive: false });
  ['pointerdown', 'keydown', 'touchstart'].forEach(k => addEventListener(k, () => { glide.on = false; }, { passive: true }));

  /* ---------- Section edges: the next section's colour rises as a ridge and splashes ---------- */
  const edges = fx ? $$('[data-ridge]').map((el, i) => { const c = document.createElement('canvas'); c.className = 'ridge'; c.setAttribute('aria-hidden', 'true'); el.append(c); return { el, c, seed: i * 7.3 + 2, x: c.getContext('2d'), k: -9 }; }) : [];
  const ink = (() => {
    const c = document.createElement('canvas'), g = fx && c.getContext('webgl', { premultipliedAlpha: true, antialias: false });
    if (!g) return null;
    const p = g.createProgram();
    [[g.VERTEX_SHADER, 'attribute vec2 a; void main(){ gl_Position=vec4(a,0.,1.); }'], [g.FRAGMENT_SHADER, `precision highp float;
      uniform vec2 uSize; uniform vec3 uC; uniform float uRise,uSplash,uSeed,uT;
      float h1(float n){ return fract(sin(n*91.7)*4375.5); }
      float n1(float x){ float i=floor(x), f=fract(x); f=f*f*(3.-2.*f); return mix(h1(i),h1(i+1.),f); }
      float n2(vec2 p){ vec2 i=floor(p), f=fract(p); f=f*f*(3.-2.*f); float a=i.x+i.y*57.; return mix(mix(h1(a),h1(a+1.),f.x),mix(h1(a+57.),h1(a+58.),f.x),f.y); }
      float ridge(float x,float w){ float e=exp(-x*x/(w*w*.2)); return uRise*(.2+.62*e+(n1(x*3.1+uSeed+uT*.05)-.5)*.42+(n1(x*8.+uSeed*2.)-.5)*.16+(n1(x*23.+uSeed)-.5)*.045); }
      void main(){
        float z=clamp(uSize.x/uSize.y*.55,.4,1.);   // narrower screens get a smaller ridge
        vec2 p=gl_FragCoord.xy/uSize.y*.7/z; float w=uSize.x/uSize.y*.35/z; p.x-=w;
        float f=ridge(p.x,w)-p.y, rough=(n2(p*26.+uSeed)-.5)*.42+(n2(p*60.)-.5)*.07;
        for(int i=0;i<11;i++){
          float k=float(i), a=h1(k+uSeed), b=h1(k*3.7+uSeed), q=clamp(uSplash*1.5-b*.5,0.,1.);
          float x=(a-.5)*w*.75; vec2 o=vec2(x*(1.+q*.35),ridge(x,w)-.035+q*(.1+.2*b)*(1.6-q));
          float r=(.011+.026*h1(k*9.1+uSeed))*smoothstep(0.,.15,q)*(1.-.55*q);
          float d=r*(1.+rough)-length((p-o)*vec2(1.,.86)), m=clamp(.5+.5*(d-f)/.014,0.,1.);
          f=mix(f,d,m)+.014*m*(1.-m);
        }
        float v=smoothstep(-.0011,.0011,f); gl_FragColor=vec4(uC*v,v);
      }`]].forEach(([t, src]) => { const s = g.createShader(t); g.shaderSource(s, src); g.compileShader(s); g.attachShader(p, s); });
    g.linkProgram(p); if (!g.getProgramParameter(p, g.LINK_STATUS)) { console.warn('Section edge:', g.getProgramInfoLog(p)); return null; }
    g.useProgram(p); g.bindBuffer(g.ARRAY_BUFFER, g.createBuffer()); g.bufferData(g.ARRAY_BUFFER, new Float32Array([-1, -1, 3, -1, -1, 3]), g.STATIC_DRAW);
    g.enableVertexAttribArray(0); g.bindAttribLocation(p, 0, 'a'); g.vertexAttribPointer(g.getAttribLocation(p, 'a'), 2, g.FLOAT, false, 0, 0);
    const u = n => g.getUniformLocation(p, n), U = { s: u('uSize'), c: u('uC'), r: u('uRise'), p: u('uSplash'), e: u('uSeed'), t: u('uT') };
    return (edge, rise, splash, time) => {
      const W = Math.round(Math.min(edge.c.clientWidth * dpr, 2200)), K = Math.round(W * edge.c.clientHeight / edge.c.clientWidth);
      if (c.width !== W || c.height !== K) { c.width = W; c.height = K; }
      if (edge.c.width !== W || edge.c.height !== K) { edge.c.width = W; edge.c.height = K; }
      const col = getComputedStyle(edge.el.dataset.ridge === 'stage' ? root : edge.el).backgroundColor.match(/[\d.]+/g).slice(0, 3).map(v => v / 255);
      g.viewport(0, 0, W, K); g.uniform2f(U.s, W, K); g.uniform3fv(U.c, col); g.uniform1f(U.r, rise); g.uniform1f(U.p, splash); g.uniform1f(U.e, edge.seed); g.uniform1f(U.t, time);
      g.drawArrays(g.TRIANGLES, 0, 3); edge.x.clearRect(0, 0, W, K); edge.x.drawImage(c, 0, 0);
    };
  })();

  /* ---------- Shapes: x, y, z, colour code ----------
   * 0 blue, 1 light blue, 2 white, 3 amber, 10+n hour block n (0..1), 20+n light moving along the deck */
  const small = innerWidth < 700;
  const N = small ? 11000 : 24000, DUST = Math.round(N * .05);
  const R = Math.random, pick = (a, b) => a + R() * (b - a), TAU = Math.PI * 2;
  const boxEdge = (w, h, d) => {           // a point on one of a box's twelve edges
    const s = () => (R() < .5 ? -.5 : .5), k = R() * (w + h + d), t = R() - .5;
    return k < w ? [t * w, s() * h, s() * d] : k < w + h ? [s() * w, t * h, s() * d] : [s() * w, s() * h, t * d];
  };
  const boxFace = (w, h, d) => {
    const a = w * h, b = h * d, c = w * d, k = R() * (a + b + c), s = R() < .5 ? -.5 : .5, u = R() - .5, v = R() - .5;
    return k < a ? [u * w, v * h, s * d] : k < a + b ? [s * w, u * h, v * d] : [u * w, s * h, v * d];
  };
  const seg = (a, b, j = .012) => { const t = R(); return a.map((v, i) => v + (b[i] - v) * t + pick(-j, j)); };

  const cap = () => {
    const k = R();
    if (k < .40) return [pick(-1.35, 1.35), .38 + pick(-.03, .03), pick(-1.35, 1.35), R() < .3 ? 2 : 1];
    if (k < .56) { const p = boxEdge(2.7, .08, 2.7); return [p[0], p[1] + .38, p[2], 2]; }
    if (k < .88) { const a = R() * TAU, h = R(), r = .86 - h * .05; return [Math.cos(a) * r, .3 - h * .8, Math.sin(a) * r, h > .93 ? 1 : 0]; }
    if (k < .92) return [...seg([0, .45, 0], [1.3, .45, 1.1]), 3];
    if (k < .95) return [...seg([1.3, .45, 1.1], [1.36, -.45, 1.16]), 3];
    const h = R(), a = R() * TAU, r = .05 + h * .09;
    return [1.36 + Math.cos(a) * r, -.45 - h * .42, 1.16 + Math.sin(a) * r, 3];
  };
  const briefcase = () => {
    const k = R();
    if (k < .48) { const p = boxFace(2.9, 1.9, .8); return [p[0], p[1] - .2, p[2], 0]; }
    if (k < .70) { const p = boxEdge(2.9, 1.9, .8); return [p[0], p[1] - .2, p[2], 1]; }
    if (k < .84) { const a = R() * Math.PI, b = R() * TAU, c = .62 + Math.cos(b) * .07; return [Math.cos(a) * c, .75 + Math.sin(a) * c * .75, Math.sin(b) * .07, 2]; }
    if (k < .94) return [pick(-1.45, 1.45), -.05 + pick(-.03, .03), (R() < .5 ? -.41 : .41), 1];
    const p = boxFace(.36, .34, .1);
    return [p[0], p[1] - .05, p[2] + .45, 3];
  };
  const blocks = () => {                   // 8 weeks across, 15 hours up
    const c = Math.floor(R() * 8), r = Math.floor(R() * 15), p = R() < .65 ? boxEdge(.3, .155, .3) : boxFace(.3, .155, .3);
    return [(c - 3.5) * .42 + p[0], (r - 7) * .22 + p[1], p[2], 10 + (c * 15 + r) / 120];
  };
  const seal = () => {
    const k = R(), z = pick(-.09, .09);
    if (k < .30) { const a = R() * TAU, r = 1.25 + .08 * Math.cos(a * 22); return [Math.cos(a) * r, .35 + Math.sin(a) * r, z, 1]; }
    if (k < .56) { const a = R() * TAU, r = Math.sqrt(R()) * 1.2; return [Math.cos(a) * r, .35 + Math.sin(a) * r, z, 0]; }
    if (k < .64) { const a = R() * TAU; return [Math.cos(a) * .95, .35 + Math.sin(a) * .95, .12, 2]; }
    if (k < .82) return [...(R() < .33 ? seg([-.5, .35, .2], [-.12, -.02, .2], .05) : seg([-.12, -.02, .2], [.55, .74, .2], .05)), 2];
    const s = R() < .5 ? -1 : 1, t = R(), w = pick(-.26, .26);
    return [s * (.42 + t * .38) + w, -.72 - t * 1.05 + (t > .85 ? Math.abs(w) * .7 : 0), -.1, R() < .7 ? 3 : 0];
  };
  const cableY = x => { const a = Math.abs(x); return a < 2.6 ? .16 + 1.75 * (a / 2.6) ** 2 : 1.91 * Math.max(0, 1 - (a - 2.6) / 3.4) ** 1.5; };
  const bridge = () => {
    const k = R(), z = R() < .5 ? -.42 : .42;
    if (k < .20) { const x = pick(-6, 6); return [x, cableY(x) + pick(-.015, .015), z, 2]; }
    if (k < .40) { const x = Math.round(pick(-5.8, 5.8) * 5) / 5; return [x, R() * cableY(x), z, 1]; }
    if (k < .58) return [pick(-8, 8), pick(-.06, 0), pick(-.42, .42), 0];
    if (k < .66) return [pick(-8, 8), R() < .5 ? 0 : -.1, z, 1];
    if (k < .80) { const p = boxFace(.2, 2.9, .16), s = R() < .5 ? -2.6 : 2.6; return [s + p[0], p[1] + .55, z + p[2], R() < .4 ? 2 : 1]; }
    if (k < .83) return [(R() < .5 ? -2.6 : 2.6) + pick(-.08, .08), [1.85, 1.2, -.3][Math.floor(R() * 3)] + pick(-.05, .05), pick(-.42, .42), 2];
    if (k < .90) return [0, .07 + pick(-.02, .02), R() < .5 ? -.2 : .2, 20 + R() * .999];
    return [pick(-9, 9), -1.15 + pick(-.04, .04), pick(-3, 3), 0];
  };

  /* ---------- WebGL ---------- */
  const canvas = $('#field');
  const gl = canvas.getContext('webgl', { alpha: true, antialias: false, premultipliedAlpha: true, powerPreference: 'high-performance' });
  const VS = `precision highp float;
    attribute vec4 a0,a1,a2,a3,a4,aR;
    uniform float uW[5]; uniform float uT,uFill,uGather,uStir,uAspect,uPx,uScale,uPush,uLight;
    uniform vec2 uRot,uMouse; uniform vec3 uPos; varying vec4 vC;
    vec4 tint(float c){
      if(uLight>.5){                       // white, pale sky and amber on Bridgeway blue
        if(c<.5) return vec4(.66,.82,1.,.62);
        if(c<1.5) return vec4(.84,.92,1.,.72);
        if(c<2.5) return vec4(1.,1.,1.,.95);
        if(c<4.) return vec4(1.,.76,.2,1.);
        if(c<12.){ float n=c-10., on=step(n,uFill-.0001), edge=on*step(uFill-n,.021)*step(uFill,.995); return mix(mix(vec4(.7,.84,1.,.28),vec4(1.,1.,1.,.9),on),vec4(1.,.76,.2,1.),edge); }
        return mix(vec4(1.,.76,.2,1.),vec4(1.),step(.5,fract(c*7.)));
      }
      if(c<.5) return vec4(.16,.42,1.,.62);
      if(c<1.5) return vec4(.42,.68,1.,.62);
      if(c<2.5) return vec4(.9,.95,1.,.72);
      if(c<4.) return vec4(1.,.64,.08,.95);
      if(c<12.){ float n=c-10.; float on=step(n,uFill-.0001); float edge=on*smoothstep(.05,.0,uFill-n)*step(uFill,.995);
        return mix(mix(vec4(.25,.42,.8,.2),vec4(.3,.58,1.,.85),on),vec4(1.,.66,.1,1.),edge); }
      return mix(vec4(1.,.7,.2,1.),vec4(1.,1.,1.,1.),step(.5,fract(c*7.)));
    }
    void main(){
      vec3 b=a4.xyz;
      if(a4.w>19.){ float d=b.z>0.?1.:-1.; b.x=mix(-8.,8.,fract((a4.w-20.)+uT*.035*d)); }
      vec3 p=a0.xyz*uW[0]+a1.xyz*uW[1]+a2.xyz*uW[2]+a3.xyz*uW[3]+b*uW[4];
      vec4 c=tint(a0.w)*uW[0]+tint(a1.w)*uW[1]+tint(a2.w)*uW[2]+tint(a3.w)*uW[3]+tint(a4.w)*uW[4];
      vec3 q=p*1.3+aR.xyz*2.;
      p+=uStir*(.35+aR.w)*vec3(sin(q.y*2.1+uT*.7),cos(q.z*1.9+uT*.6),sin(q.x*2.3+uT*.8))*.22;
      p+=.012*sin(uT*1.4+aR.xyz*40.);
      float g=clamp(uGather*1.7-aR.w*.7,0.,1.); g=1.-pow(1.-g,3.);
      p=mix(aR.xyz*vec3(9.,6.,5.),p,g);
      float cy=cos(uRot.x),sy=sin(uRot.x),cx=cos(uRot.y),sx=sin(uRot.y);
      p=vec3(cy*p.x+sy*p.z,p.y,-sy*p.x+cy*p.z);
      p=vec3(p.x,cx*p.y-sx*p.z,sx*p.y+cx*p.z);
      p=p*uScale+uPos;
      if(aR.w<0.){ p=aR.xyz*vec3(8.,5.,4.)+vec3(0.,.15*sin(uT*.2+aR.x*20.),0.); c=uLight>.5?vec4(1.,1.,1.,.3):vec4(.4,.62,1.,.4); }
      float z=max(7.-p.z,.2); vec2 s=vec2(p.x*2.75/uAspect,p.y*2.75)/z;
      vec2 d=(s-uMouse)*vec2(uAspect,1.); float l=length(d)+.0001;
      s+=d/l*vec2(1./uAspect,1.)*uPush*.16*exp(-l*l*22.);
      gl_Position=vec4(s,0.,1.); gl_PointSize=max(uPx*(.75+abs(aR.w)*.8)*7./z,1.);
      vC=vec4(c.rgb,c.a*(.35+.65*g));
    }`;
  const FS = `precision mediump float; varying vec4 vC; uniform float uSolid;
    void main(){ float r=length(gl_PointCoord-.5); float a=smoothstep(.5,.15,r)*vC.a; if(uSolid>.5){ gl_FragColor=vec4(vC.rgb*a,a); return; } gl_FragColor=vec4(vC.rgb*a,a*.6); }`;
  let U = null;
  function setup() {
    if (!gl) return false;
    const pr = gl.createProgram();
    for (const [t, src] of [[gl.VERTEX_SHADER, VS], [gl.FRAGMENT_SHADER, FS]]) {
      const s = gl.createShader(t); gl.shaderSource(s, src); gl.compileShader(s); gl.attachShader(pr, s);
    }
    gl.linkProgram(pr);
    if (!gl.getProgramParameter(pr, gl.LINK_STATUS)) return false;
    gl.useProgram(pr);
    const put = (name, pts) => {
      const d = new Float32Array(N * 4);
      pts.forEach((p, i) => d.set(p, i * 4));
      const loc = gl.getAttribLocation(pr, name);
      gl.bindBuffer(gl.ARRAY_BUFFER, gl.createBuffer()); gl.bufferData(gl.ARRAY_BUFFER, d, gl.STATIC_DRAW);
      gl.enableVertexAttribArray(loc); gl.vertexAttribPointer(loc, 4, gl.FLOAT, false, 0, 0);
    };
    // Sort every shape the same way (left to right, then bottom to top) so each particle travels to a
    // nearby place in the next shape. One shared shuffle keeps the drifting dust evenly spread.
    const strips = 70, per = Math.ceil(N / strips), order = Array.from({ length: N }, (_, i) => i);
    for (let i = N - 1; i > 0; i--) { const j = Math.floor(R() * (i + 1)); [order[i], order[j]] = [order[j], order[i]]; }
    [cap, briefcase, blocks, seal, bridge].forEach((f, k) => {
      const pts = Array.from({ length: N }, f).sort((a, b) => a[0] - b[0]), sorted = [];
      for (let s = 0; s < N; s += per) sorted.push(...pts.slice(s, s + per).sort((a, b) => a[1] - b[1]));
      put('a' + k, order.map(i => sorted[i]));
    });
    put('aR', order.map((_, i) => [pick(-1, 1), pick(-1, 1), pick(-1, 1), i < DUST ? -R() - .001 : R()]));
    U = {};
    ['uW', 'uT', 'uFill', 'uGather', 'uStir', 'uAspect', 'uPx', 'uScale', 'uPush', 'uLight', 'uSolid', 'uRot', 'uMouse', 'uPos'].forEach(n => { U[n] = gl.getUniformLocation(pr, n); });
    gl.enable(gl.BLEND);
    return true;
  }
  let ready = setup();
  canvas.addEventListener('webglcontextlost', e => { e.preventDefault(); ready = false; });
  canvas.addEventListener('webglcontextrestored', () => { ready = setup(); size(); });

  /* ---------- Scroll ---------- */
  const story = $('.story'), sheet = $('.sheet'), finale = $('#finale'), hero = $('.hero'), steps = $$('.step'), ticks = $$('.ticks i'), cards = $$('.card'), hours = $('#hours'), roll = $('.roll > span'), notes = $$('.weeks li'), join = $('#join');
  let noteNow = -1;
  let vw = 0, vh = 0, dpr = 1, rem = 1, sharp = 1, late = 0;   // rem: how much the page is enlarged on big screens
  function size() {
    vw = innerWidth; vh = innerHeight; rem = parseFloat(getComputedStyle(root).fontSize) / 16;
    dpr = Math.min(devicePixelRatio || 1, 2, Math.sqrt(3.7e6 / (vw * vh))) * sharp;   // keeps 4K TVs smooth
    canvas.width = Math.round(canvas.clientWidth * dpr); canvas.height = Math.round(canvas.clientHeight * dpr);
  }
  addEventListener('resize', size); size();

  // Where each shape sits: x, y, scale, turn, tilt
  const WIDE = [[1.72, -.1, .96, .45, .42], [1.75, 0, .98, -.5, .16], [1.85, 0, 1.05, -.5, .12], [1.8, 0, 1.12, -.3, .05], [0, -1.7, .8, .42, .1]];
  // The cap rides higher when the example week card sits below it, so the tassel stays clear of the card.
  const placeCap = () => { WIDE[0][1] = proof && getComputedStyle(proof).display !== 'none' ? .32 : -.1; };
  addEventListener('resize', placeCap); placeCap();
  const TALL = [[0, -.02, .5, .55, .42], [0, .95, .55, -.5, .16], [0, 1.06, .5, -.5, .12], [0, .95, .6, -.3, .05], [0, -.7, .5, .55, .1]];
  const mouse = { x: 0, y: 0, tx: 0, ty: 0, push: 0, on: 0 };
  addEventListener('pointermove', e => { if (e.pointerType === 'mouse') { mouse.tx = e.clientX / vw * 2 - 1; mouse.ty = 1 - e.clientY / vh * 2; mouse.on = 1; } });
  root.addEventListener('pointerleave', () => { mouse.on = 0; });

  let shape = 0, fill = 0, gather = fx ? 0 : 1, last = 0, t = 0, stepNow = 0;
  function frame(now) {
    const dt = Math.min((now - last) / 1000 || .016, .05); last = now; t += dt;
    if (glide.on) {
      const left = glide.to - scrollY, go = Math.abs(left) < .6;
      scrollTo({ top: go ? glide.to : scrollY + left * (1 - Math.exp(-dt * 9)), behavior: 'instant' });
      if (go) glide.on = false;
    }
    const sr = story.getBoundingClientRect(), sh = sheet.getBoundingClientRect(), fr = finale.getBoundingClientRect();
    const p = clamp(-sr.top / Math.max(1, sr.height - vh * (fx ? 2 : 1)));
    const inFinale = fr.top < vh * 1.02;

    // Chapter text, progress and counter
    const idx = p < .12 ? 0 : p < .86 ? 1 : 2;
    if (idx !== stepNow) { stepNow = idx; steps.forEach((s, i) => { s.classList.toggle('is-on', i === idx); s.classList.toggle('was', i < idx); }); }
    const cut = [0, .12, .86, 1];
    ticks.forEach((k, i) => k.style.setProperty('--f', clamp((p - cut[i]) / (cut[i + 1] - cut[i])).toFixed(3)));
    fill += ((fx ? clamp((p - .16) / .66) : 1) - fill) * (fx ? Math.min(1, dt * 8) : 1);
    if (fill > .9985) fill = 1;

    // The week number rests while its 15 hours stack up, then rolls to the next
    const wk = fill * 8, at = Math.min(7, Math.floor(wk)), done = smooth(.62, 1, wk - at), turn = at < 7 ? done : 0;
    const n = String(Math.round((at + done) * 15)); if (hours.textContent !== n) hours.textContent = n;   // a week counts once it is verified
    roll.style.transform = `translateY(${(-(at + turn) / 8 * 100).toFixed(3)}%)`;
    const note = at + (turn > .5 ? 1 : 0);
    if (note !== noteNow) { noteNow = note; notes.forEach((l, i) => { l.classList.toggle('on', i === note); l.classList.toggle('was', i < note); }); }

    if (ink) edges.forEach(g => {
      const top = g.el.getBoundingClientRect().top, up = (vh - top) / vh;
      if (top < 0 || up < -.1 || (Math.abs(up - g.k) < .0004 && g.w === vw && g.th === root.dataset.theme)) return;
      g.k = up; g.w = vw; g.th = root.dataset.theme; ink(g, .05 + .4 * smooth(-.05, .62, up), smooth(.12, .85, up), up * 6);
    });

    // The headline leaves the way it came in, line by line
    if (fx) { const out = clamp(scrollY / vh / .42); if (hero.out !== out) { hero.out = out; hero.style.setProperty('--out', out.toFixed(3)); hero.classList.toggle('gone', out === 1); } }

    const light = sh.top < 30 * rem && sh.bottom > 40 * rem;
    nav.classList.toggle('on-light', light);
    nav.classList.toggle('on-stage', !light);
    const jr = join.getBoundingClientRect(); nav.classList.toggle('on-band', light && jr.top < 30 * rem && jr.bottom > 40 * rem);
    canvas.classList.toggle('flat', inFinale);   // plain ground, so the last section's edge has no seam
    if (fx) cards.forEach((c, i) => {
      const nx = cards[i + 1]; if (!nx) return;
      const a = c.getBoundingClientRect(), b = nx.getBoundingClientRect();
      c.style.setProperty('--c', clamp(1 - (b.top - a.top) / c.offsetHeight).toFixed(3));
    });

    // Slow device: draw fewer pixels
    if (fx && t > 2) { late = dt > .026 ? late + 1 : Math.max(0, late - 1); if (late > 40 && sharp > .5) { sharp *= .75; late = 0; size(); } }

    // Draw only while the shapes can be seen
    if (ready && (sh.top > 0 || sh.bottom < vh + 2)) {
      let want = smooth(.35, .95, 1 - sr.top / vh) + smooth(.05, .15, p) + smooth(.82, .89, p);
      if (inFinale) want = 4;
      if (!fx) want = Math.round(want);
      if (inFinale || shape > 3.01) shape = want;   // the switch to the bridge happens behind the white sheet
      else shape += (want - shape) * (fx ? Math.min(1, dt * 7) : 1);
      gather = inFinale && fx ? smooth(.2, 1, 1 - fr.top / vh) : Math.min(1, gather + dt / 2.2);

      const i = Math.min(3, Math.floor(shape)), e = smooth(0, 1, shape - i), w = [0, 0, 0, 0, 0];
      w[i] = 1 - e; w[i + 1] = e;
      const P = vw / vh < .9 ? TALL : WIDE, pose = P[i].map((v, k) => v + (P[i + 1][k] - v) * e);
      if (P === WIDE) pose[0] *= clamp(vw / vh / 1.6, .72, 1.2);
      if (inFinale) pose[1] -= Math.max(0, fr.top / vh) * 5.1;   // the bridge scrolls in with its heading, never behind it
      const ease = Math.min(1, dt * 5);
      mouse.x += (mouse.tx - mouse.x) * ease; mouse.y += (mouse.ty - mouse.y) * ease; mouse.push += (mouse.on - mouse.push) * ease;
      const sway = fx ? 1 - w[4] * .8 : 0;
      gl.viewport(0, 0, canvas.width, canvas.height); gl.clearColor(0, 0, 0, 0); gl.clear(gl.COLOR_BUFFER_BIT);
      const day = root.dataset.theme !== 'dark';
      gl.blendFunc(gl.ONE, day ? gl.ONE_MINUS_SRC_ALPHA : gl.ONE); gl.uniform1f(U.uLight, +day); gl.uniform1f(U.uSolid, +day);
      gl.uniform1fv(U.uW, w); gl.uniform1f(U.uT, fx ? t : 0); gl.uniform1f(U.uFill, fill); gl.uniform1f(U.uGather, gather);
      gl.uniform1f(U.uStir, fx ? 4 * e * (1 - e) : 0); gl.uniform1f(U.uAspect, canvas.width / canvas.height);
      gl.uniform1f(U.uPx, (small ? 1.9 : 2.1) * (day ? 1.3 : 1) * dpr * clamp(vh / 900, .8, 3)); gl.uniform1f(U.uScale, pose[2]); gl.uniform1f(U.uPush, fx ? mouse.push : 0);
      gl.uniform2f(U.uRot, pose[3] + sway * (Math.sin(t * .45) * .38 + mouse.x * .25), pose[4] + (fx ? -mouse.y * .1 + Math.sin(t * .6) * .04 * sway : 0));
      gl.uniform2f(U.uMouse, mouse.x, mouse.y); gl.uniform3f(U.uPos, pose[0], pose[1], 0);
      gl.drawArrays(gl.POINTS, 0, N);
    }
    if (fx) requestAnimationFrame(frame);
  }
  if (fx) requestAnimationFrame(frame);
  else {
    const once = () => requestAnimationFrame(frame);
    ['scroll', 'resize'].forEach(ev => addEventListener(ev, once, { passive: true }));
    once();
  }
})();
