# בונה את "ערכת פיתוח התוספים" שמצורפת להורדה ומוטמעת ב-EXE: SDK, תבניות ומדריך (בלי קוד המקור של התוכנה)
# שימוש: python3 tools/make_devkit.py <גרסה>   ← יוצר artifacts/PluginDevKit/ ו-artifacts/PluginDevKit.zip
import os, re, shutil, subprocess, sys, zipfile
V = sys.argv[1]
root = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
out = os.path.join(root, 'artifacts', 'PluginDevKit')
shutil.rmtree(out, ignore_errors=True); os.makedirs(out)
env = dict(os.environ, DOTNET_ROOT='/opt/msdotnet')
subprocess.run(['/opt/msdotnet/dotnet', 'build', os.path.join(root, 'src/Gadgets.Sdk/Gadgets.Sdk.csproj'), '-c', 'Release', '-v', 'q', '-nologo'], check=True, env=env, stdout=subprocess.DEVNULL)
sdkbin = os.path.join(root, 'src/Gadgets.Sdk/bin/Release')
for dp, _, fs in os.walk(sdkbin):
    for f in fs:
        if f in ('Gadgets.Sdk.dll', 'Gadgets.Sdk.xml'): shutil.copy(os.path.join(dp, f), out)
assert os.path.exists(os.path.join(out, 'Gadgets.Sdk.dll'))
shutil.copytree(os.path.join(root, 'templates'), os.path.join(out, 'templates'))
# בערכה התבנית מפנה ל-DLL שבשורש הערכה במקום לפרויקט ה-SDK שבמאגר
cp = os.path.join(out, 'templates/DotnetGadget/MyGadget.csproj')
s = open(cp, encoding='utf-8').read()
s = re.sub(r'<ProjectReference Include="[^"]*Gadgets\.Sdk\.csproj">.*?</ProjectReference>',
           lambda m: '<Reference Include="Gadgets.Sdk">\n      <HintPath>..\\..\\Gadgets.Sdk.dll</HintPath>\n      <Private>false</Private>\n    </Reference>', s, flags=re.S)
s = re.sub(r'\s*מחוץ למאגר הקוד אפשר להפנות.*?\n', '\n', s)
open(cp, 'w', encoding='utf-8').write(s)
md = open(os.path.join(root, 'docs/PLUGIN_DEV_GUIDE.md'), encoding='utf-8').read()
name = f'מדריך-פיתוח-תוספים-v{V}'
open(os.path.join(out, name + '.md'), 'w', encoding='utf-8').write(md)
css = os.path.join(root, 'artifacts', 'guide.css')
open(css, 'w').write('body{direction:rtl;font-family:"Segoe UI",Arial,sans-serif;max-width:900px;margin:40px auto;padding:0 20px;line-height:1.7;color:#1d1d24;background:#fafafc}'
    'pre,code{direction:ltr;text-align:left;font-family:Consolas,monospace;background:#efeff5;border-radius:6px}pre{padding:12px;overflow:auto}code{padding:1px 5px}'
    'table{border-collapse:collapse}td,th{border:1px solid #ccc;padding:6px 10px}h1,h2{color:#3b2a8a}blockquote{border-right:4px solid #7a5cff;margin:0;padding:4px 14px;background:#f1edff}')
subprocess.run(['pandoc', '-f', 'gfm', '-t', 'html5', '-s', '--metadata', f'title=מדריך פיתוח תוספים (גרסה {V})', '--metadata', 'lang=he', '--metadata', 'dir=rtl',
                '--embed-resources', '--css', css, '-o', os.path.join(out, name + '.html')], input=md.encode('utf-8'), check=True)
z = os.path.join(root, 'artifacts', 'PluginDevKit.zip')
if os.path.exists(z): os.remove(z)
with zipfile.ZipFile(z, 'w', zipfile.ZIP_DEFLATED) as zf:
    for dp, _, fs in os.walk(out):
        for f in fs:
            full = os.path.join(dp, f); zf.write(full, os.path.relpath(full, out))
print('devkit', V, sorted(os.listdir(out)))
