"""Import the preserved static reference into the ASP.NET Core Razor project.

Run once for the initial migration. The reference files remain untouched.
Do not rerun over subsequent Razor changes without reviewing the diff.
"""
from pathlib import Path
import html
import json
import posixpath
import re
import shutil

ROOT = Path(__file__).resolve().parents[1]
APP = ROOT / 'src/Bridgeway.Web'
PUBLIC = APP / 'wwwroot'
PAGES = {
    'home': ('index', 'Index', '/'),
    'login': ('login', 'Account/Login', '/Account/Login'),
    'account-settings': ('account-settings', 'Account/Settings', '/Account/Settings'),
    'student-dashboard': ('student-dashboard', 'Student/Dashboard', '/Student/Dashboard'),
    'student-profile': ('student-profile', 'Student/Profile', '/Student/Profile'),
    'company-dashboard': ('company-dashboard', 'Company/Dashboard', '/Company/Dashboard'),
    'company-listings': ('company-listings', 'Company/Listings', '/Company/Listings'),
    'company-post-role': ('company-post-role', 'Company/PostInternship', '/Company/PostInternship'),
    'company-profile': ('company-profile', 'Company/Profile', '/Company/Profile'),
    'company-candidates': ('company-candidates', 'Company/Applications', '/Company/Applications'),
    'admin-dashboard': ('admin-dashboard', 'College/Dashboard', '/College/Dashboard'),
    'admin-register-student': ('admin-register-student', 'College/RegisterStudent', '/College/RegisterStudent'),
    'supervisor-dashboard': ('supervisor-dashboard', 'Supervisor/Dashboard', '/Supervisor/Dashboard'),
    'platform-admin': ('platform-admin', 'Platform/Dashboard', '/Platform/Dashboard'),
    'database-reference': ('database', 'Reference/Database', '/Reference/Database'),
}
ROUTES = {f'/pages/{key}/{value[0]}.html': value[2] for key, value in PAGES.items() if key != 'database-reference'}
ROUTES.update({'/index.html': '/', '/docs/database/database.html': '/Reference/Database'})

def write(path, value):
    path.parent.mkdir(parents=True, exist_ok=True)
    path.write_text(value, encoding='utf-8', newline='\n')

def rewrite_js(text):
    for old, route in ROUTES.items():
        if not old.startswith('/pages/'):
            continue
        tail = old.removeprefix('/pages/')
        for prefix in ('../../pages/', '../pages/', '/pages/', 'pages/', '../'):
            text = text.replace(prefix + tail, route)
    text = text.replace("/\\/pages\\/(home|login)\\//.test(location.pathname)", "['home','login'].includes(document.documentElement.dataset.page)")
    text = text.replace("/\\/(student-profile|company-profile|account-settings)\\//.test(location.pathname)", "['student-profile','company-profile','account-settings'].includes(document.documentElement.dataset.page)")
    text = text.replace("/\\/student-(dashboard|profile)\\//.test(location.pathname)", "['student-dashboard','student-profile'].includes(document.documentElement.dataset.page)")
    text = text.replace("/\\/student-(dashboard|profile)\\//.test(new URL(link.href).pathname)", "/^\\/Student\\/(Dashboard|Profile)$/i.test(new URL(link.href).pathname)")
    text = text.replace("location.pathname.endsWith('-dashboard.html')", "(document.documentElement.dataset.page||'').endsWith('-dashboard')")
    for key in ('account-settings', 'company-post-role'):
        text = text.replace(f"location.pathname.endsWith('{key}.html')", f"document.documentElement.dataset.page==='{key}'")
    text = text.replace("location.pathname.includes('/platform-admin/')", "document.documentElement.dataset.page==='platform-admin'")
    return text

def url(value, source):
    if not value or value.startswith(('#', '/', 'http:', 'https:', 'data:', 'mailto:', 'tel:', 'javascript:', 'blob:')):
        return value
    base, *suffix = re.split(r'(?=[?#])', value, maxsplit=1)
    target = '/' + posixpath.normpath(posixpath.join(source.parent.as_posix(), base))
    if target in ROUTES:
        return ROUTES[target] + ''.join(suffix)
    if target.startswith('/pages/'):
        target = target.replace('/pages/', '/page-assets/', 1)
    elif target.startswith('/docs/database/'):
        target = target.replace('/docs/database/', '/page-assets/database-reference/', 1)
    elif target.startswith('/database/'):
        target = target.replace('/database/', '/Reference/Files/', 1)
    return target + ''.join(suffix)

def markup(value, source):
    value = re.sub(r'\b(href|src|action|poster)=("|\')(.*?)\2', lambda m: m[1] + '=' + m[2] + url(m[3], source) + m[2], value, flags=re.S)
    return value.replace('@', '@@')

# Only the untouched scaffold supplied by dotnet new is removed here.
for relative in ('Pages/Privacy.cshtml', 'Pages/Privacy.cshtml.cs', 'Pages/Shared/_Layout.cshtml.css', 'Pages/Shared/_ValidationScriptsPartial.cshtml', 'wwwroot/lib', 'wwwroot/css', 'wwwroot/js', 'wwwroot/favicon.ico'):
    target = (APP / relative).resolve()
    assert target.is_relative_to(APP.resolve())
    if target.is_dir():
        shutil.rmtree(target)
    elif target.exists():
        target.unlink()
for folder in ('shared/css', 'shared/js', 'shared/vendor', 'shared/assets', 'assets'):
    if (ROOT / folder).exists():
        shutil.copytree(ROOT / folder, PUBLIC / folder, dirs_exist_ok=True)
for folder in (ROOT / 'pages').iterdir():
    if folder.is_dir():
        for source in folder.rglob('*'):
            if source.is_file() and source.suffix != '.html':
                dest = PUBLIC / 'page-assets' / source.relative_to(ROOT / 'pages')
                dest.parent.mkdir(parents=True, exist_ok=True)
                shutil.copy2(source, dest)
for source in (ROOT / 'docs/database').glob('*'):
    if source.suffix in ('.js', '.css'):
        dest = PUBLIC / 'page-assets/database-reference' / source.name
        dest.parent.mkdir(parents=True, exist_ok=True)
        shutil.copy2(source, dest)
for source in PUBLIC.rglob('*.js'):
    write(source, rewrite_js(source.read_text(encoding='utf-8-sig')))

definitions = []
manifest = []
for key, (file, page, route) in PAGES.items():
    source = Path(f'pages/{key}/{file}.html') if key != 'database-reference' else Path('docs/database/database.html')
    original = (ROOT / source).read_text(encoding='utf-8-sig')
    title = html.unescape(re.search(r'<title>(.*?)</title>', original, re.S)[1])
    head = re.search(r'<head>(.*?)</head>', original, re.S)[1]
    head = re.sub(r'<title>.*?</title>|<meta\s+(?:charset=[^>]*|name="viewport"[^>]*)>', '', head, flags=re.S)
    bodymatch = re.search(r'<body([^>]*)>(.*)</body>', original, re.S)
    attrs, body = bodymatch[1], bodymatch[2]
    attr = lambda name: (re.search(fr'\b{name}="([^"]*)"', attrs) or ['', ''])[1]
    # Keep the original footer resource ordering, including late CSS overrides.
    footer = re.search(r'((?:\s*(?:<script\b[^>]*>.*?</script>|<link\b[^>]*>))+)\s*$', body, re.S)
    scripts = ''
    if footer:
        scripts = footer[1]
        body = body[:footer.start()]
    body = markup(body, source)
    aside = re.search(r'<aside\b.*?</aside>', body, re.S)
    if aside:
        partial = f'Sidebars/_{key.replace("-", "_")}'
        write(APP / f'Pages/Shared/{partial}.cshtml', '@model Bridgeway.Web.Pages.BridgewayPageModel\n' + aside[0] + '\n')
        body = body[:aside.start()] + f'<partial name="{partial}" model="Model" />' + body[aside.end():]
    namespace = 'Bridgeway.Web.Pages' + ('.' + page.rsplit('/', 1)[0].replace('/', '.') if '/' in page else '')
    classname = page.split('/')[-1] + 'Model'
    content = f'@page "{route}"\n@model {namespace}.{classname}\n@{{ Layout = "_Layout"; }}\n@section Head {{\n{markup(head, source).strip()}\n}}\n{body.strip()}\n'
    if scripts:
        content += '\n@section Scripts {\n' + markup(scripts, source).strip() + '\n}\n'
    write(APP / f'Pages/{page}.cshtml', content)
    handler = 'public void OnGet() { }'
    if key == 'company-candidates':
        handler = 'public IActionResult OnGet() => Redirect("/Company/Dashboard" + Request.QueryString + "#tab-candidates");'
    elif key == 'admin-register-student':
        handler = 'public IActionResult OnGet() => Redirect("/College/Dashboard?create=student#tab-students");'
    write(APP / f'Pages/{page}.cshtml.cs', f'using Microsoft.AspNetCore.Mvc;\n\nnamespace {namespace};\n\npublic sealed class {classname} : BridgewayPageModel\n{{\n    public {classname}() : base("{key}") {{ }}\n\n    {handler}\n}}\n')
    definitions.append((key, title, attr('class'), attr('id'), attr('data-portal-role')))
    manifest.append({'key': key, 'source': source.as_posix(), 'page': page, 'route': route})

entries = '\n'.join('        [' + json.dumps(d[0]) + '] = new(' + ', '.join(json.dumps(v, ensure_ascii=False) for v in d) + '),' for d in definitions)
write(APP / 'Pages/BridgewayPageModel.cs', '''using Microsoft.AspNetCore.Mvc.RazorPages;

namespace Bridgeway.Web.Pages;

public record PageDefinition(string Key, string Title, string BodyClass, string BodyId, string Role);

// Presentation context only. Backend authentication and authorization are not connected yet.
public abstract class BridgewayPageModel(string pageKey) : PageModel
{
    private static readonly IReadOnlyDictionary<string, PageDefinition> Definitions = new Dictionary<string, PageDefinition>
    {
''' + entries + '''
    };

    public PageDefinition Definition => Definitions[pageKey];
    public string PortalRole
    {
        get
        {
            if (pageKey != "account-settings") return Definition.Role;
            var role = Request.Query["role"].ToString();
            return role is "student" or "company" or "admin" or "supervisor" or "platform_admin" ? role : "student";
        }
    }
}
''')
write(APP / 'migration-manifest.json', json.dumps({'pages': manifest, 'legacyRoutes': ROUTES}, indent=2) + '\n')
print(f'Converted {len(manifest)} pages. Original reference files were preserved.')
