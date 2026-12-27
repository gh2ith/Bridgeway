(() => {
  'use strict';
  const $ = id => document.getElementById(id);
  const source = JSON.parse($('cohorts').textContent);
  const fields = ['active', 'completed', 'left', 'hours', 'certificates'];
  const outcomes = [['active', 'Active', '#2563eb'], ['completed', 'Completed', '#0a8974'], ['left', 'Ended early', '#d28a19']];
  const number = n => n.toLocaleString('en-US');
  const total = r => r.active + r.completed + r.left;
  const rate = r => total(r) ? (100 * r.completed / total(r)).toFixed(1) + '%' : '—';
  const values = r => [total(r), r.active, r.completed, r.left, r.hours, r.certificates].map(number).concat(rate(r));
  const blank = name => ({ name, active:0, completed:0, left:0, hours:0, certificates:0 });
  const element = (tag, text) => {
    const node = document.createElement(tag);
    node.textContent = text;
    return node;
  };

  for (const key of ['year', 'department']) {
    const choices = [...new Set(source.map(row => row[key]))];
    choices.sort(key === 'year' ? (a,b) => b-a : (a,b) => a.localeCompare(b));
    for (const choice of choices) $(key).add(new Option(choice, choice));
  }

  function render() {
    const group = $('group').value;
    const dimension = $('group').selectedOptions[0].text;
    const groups = new Map(), summary = blank('Total');
    for (const row of source) {
      if ($('year').value && String(row.year) !== $('year').value) continue;
      if ($('department').value && row.department !== $('department').value) continue;
      const key = group === 'company' ? row.companyId : row.department;
      if (!groups.has(key)) groups.set(key, blank(row[group]));
      for (const field of fields) {
        groups.get(key)[field] += row[field];
        summary[field] += row[field];
      }
    }
    const rows = [...groups.values()].sort((a,b) => total(b)-total(a) || a.name.localeCompare(b.name));
    const metrics = [['Placements', number(total(summary))], ['Completion rate', rate(summary)],
      ['Verified hours', number(summary.hours)], ['Certificates issued', number(summary.certificates)]];
    $('metrics').replaceChildren(...metrics.map(([label,value]) => {
      const card = element('article', label);
      card.append(element('strong', value));
      return card;
    }));
    $('distribution').replaceChildren();
    $('legend').replaceChildren();
    for (const [key,label,color] of outcomes) {
      const bar = document.createElement('span');
      bar.style.background = color;
      bar.style.width = 100 * summary[key] / (total(summary) || 1) + '%';
      $('distribution').append(bar);
      const entry = element('span', label + ' · ' + number(summary[key]));
      entry.style.setProperty('--color', color);
      $('legend').append(entry);
    }
    $('comparison').textContent = dimension + ' comparison';
    $('dimension').textContent = dimension;
    $('empty').hidden = !!rows.length;
    document.querySelector('.scroll').hidden = !rows.length;
    document.querySelector('tbody').replaceChildren(...rows.map(row => {
      const tr = document.createElement('tr');
      const heading = element('th', row.name);
      heading.scope = 'row';
      tr.append(heading, ...values(row).map(v => element('td',v)));
      return tr;
    }));
    $('download').disabled = !rows.length;
    $('download').onclick = () => {
      try {
        const blob = report(rows, metrics, dimension, summary);
        const url = URL.createObjectURL(blob);
        const link = document.createElement('a');
        link.href = url;
        link.download = 'Bridgeway-' + group + '-' + ($('year').value || 'all-years') + '.pdf';
        link.click();
        setTimeout(() => URL.revokeObjectURL(url), 60000);
        $('notice').textContent = 'Watermarked PDF prepared for download.';
      } catch (error) {
        console.error(error);
        $('notice').textContent = 'Could not prepare the PDF. Try a smaller selection or reload the page.';
      }
    };
  }

  // Draw at twice the PDF resolution so names in any browser-supported script survive export.
  function report(rows, metrics, dimension, summary) {
    const canvas = document.createElement('canvas');
    canvas.width = 1684;
    canvas.height = 1190;
    const ctx = canvas.getContext('2d');
    ctx.scale(2,2);
    const navy = '#17365d', muted = '#475f7a', blue = '#2058cf';
    function text(value, x, y, size, weight, width, color = navy, align = 'left') {
      ctx.fillStyle = color;
      ctx.textAlign = align;
      ctx.font = weight + ' ' + size + 'px "Segoe UI", sans-serif';
      ctx.fillText(value,x,y,width);
    }
    const college = $('college').textContent;
    const scope = 'Start year: ' + $('year').selectedOptions[0].text + '   /   ' + $('department').selectedOptions[0].text;
    const date = new Date().toISOString().slice(0,16).replace('T',' ') + ' UTC';
    const perPage = 12;
    const pages = Math.ceil(rows.length/perPage);
    const positions = [351,411,493,573,649,731,801];
    const labels = ['Placements','Active','Completed','Ended early','Verified h','Certificates','Rate'];
    const images = [];
    for (let page=0; page<pages; page++) {
      ctx.fillStyle = 'white';
      ctx.fillRect(0,0,842,595);
      ctx.fillStyle = blue;
      ctx.fillRect(0,0,842,6);
      text('Bridgeway',36,38,18,700,140,blue);
      text(college,806,38,14,600,600,navy,'right');
      text(dimension + ' comparison',36,76,24,700,765);
      text(scope,36,98,12,400,765,muted);
      ctx.fillStyle = '#eef4fc';
      ctx.fillRect(36,114,770,60);
      metrics.forEach(([label,value],i) => {
        text(label,48+i*192,134,11,500,176,muted);
        text(value,48+i*192,161,19,700,176);
      });
      const tableRow = (name, cells, y, weight) => {
        text(name,40,y,11,weight,228);
        cells.forEach((v,i) => text(v,positions[i],y,11,weight,positions[i]-(positions[i-1] || 270)-6,navy,'right'));
      };
      tableRow(dimension,labels,201,700);
      rows.slice(page*perPage,(page+1)*perPage).forEach((row,i) => {
        const y = 226+i*23;
        ctx.fillStyle = '#dce6f1';
        ctx.fillRect(36,y-16,770,0.7);
        tableRow(row.name,values(row),y,400);
      });
      ctx.fillStyle = '#eef4fc';
      ctx.fillRect(36,491,770,24);
      tableRow('All selected placements',values(summary),507,700);
      text('Rate = completed placements / all placements in the group. Hours include verified weeks only.',36,536,10,400,765,muted);
      text('Internal use   /   ' + date,36,570,11,500,500,muted);
      text('Page ' + (page+1) + ' of ' + pages,806,570,11,500,160,muted,'right');
      ctx.save();
      ctx.translate(421,320);
      ctx.rotate(-0.35);
      ctx.globalAlpha = 0.105;
      text('BRIDGEWAY',0,0,74,800,560,blue,'center');
      text(college,0,34,24,700,530,blue,'center');
      ctx.restore();
      images.push(Uint8Array.from(atob(canvas.toDataURL('image/jpeg',0.94).split(',')[1]), c => c.charCodeAt(0)));
    }
    return pdf(images,canvas.width,canvas.height);
  }
  // One flattened image per page, including its watermark. Offsets are byte counts.
  function pdf(images,width,height) {
    const encoder = new TextEncoder(), parts = [], offsets = [0];
    let length = 0;
    const push = value => {
      const bytes = typeof value === 'string' ? encoder.encode(value) : value;
      parts.push(bytes);
      length += bytes.length;
    };
    function object(id, body, stream) {
      offsets[id] = length;
      push(id + ' 0 obj\n<< ' + body);
      if (stream) {
        push(' /Length ' + stream.length + ' >>\nstream\n');
        push(stream);
        push('\nendstream');
      } else push(' >>');
      push('\nendobj\n');
    }
    push('%PDF-1.4\n');
    object(1,'/Type /Catalog /Pages 2 0 R');
    const kids = images.map((_,i) => (3+i*3) + ' 0 R').join(' ');
    object(2,'/Type /Pages /Kids [' + kids + '] /Count ' + images.length);
    images.forEach((image,i) => {
      const id = 3+i*3;
      object(id,'/Type /Page /Parent 2 0 R /MediaBox [0 0 842 595] /Resources << /XObject << /Img ' +
        (id+1) + ' 0 R >> >> /Contents ' + (id+2) + ' 0 R');
      object(id+1,'/Type /XObject /Subtype /Image /Width ' + width + ' /Height ' + height +
        ' /ColorSpace /DeviceRGB /BitsPerComponent 8 /Filter /DCTDecode',image);
      object(id+2,'','q 842 0 0 595 0 0 cm /Img Do Q');
    });
    const start = length;
    push('xref\n0 ' + offsets.length + '\n0000000000 65535 f \n');
    for (const offset of offsets.slice(1)) push(String(offset).padStart(10,'0') + ' 00000 n \n');
    push('trailer\n<< /Size ' + offsets.length + ' /Root 1 0 R >>\nstartxref\n' + start + '\n%%EOF');
    return new Blob(parts,{type:'application/pdf'});
  }

  for (const select of document.querySelectorAll('select')) select.addEventListener('change',render);
  $('reset').onclick = () => {
    for (const select of document.querySelectorAll('select')) select.selectedIndex = 0;
    render();
  };
  render();
})();
