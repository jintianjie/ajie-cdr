# -*- coding: utf-8 -*-
# 编译 AjieHost_v22.dll（v1.20：Hooks 钩子 → 薄 SDK 的 Ui 走阿杰非模态窗）
import subprocess, os

BASE = os.path.dirname(os.path.abspath(__file__))
csc_candidates = [
    r"C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe",
    r"C:\Windows\Microsoft.NET\Framework\v4.0.30319\csc.exe",
]
csc = next(c for c in csc_candidates if os.path.exists(c))
refroot = r"C:\Program Files (x86)\Reference Assemblies\Microsoft\Framework\.NETFramework\v4.8"
import glob
corel_candidates = sorted(glob.glob(r"C:\Program Files\Corel\CorelDRAW Graphics Suite\*\Programs64\Assemblies\Corel.Interop.VGCore.dll"), reverse=True)
corel = corel_candidates[0] if corel_candidates else r"C:\Program Files\Corel\CorelDRAW Graphics Suite\27\Programs64\Assemblies\Corel.Interop.VGCore.dll"

refs = ["System.Xaml.dll", "PresentationCore.dll", "PresentationFramework.dll", "WindowsBase.dll"]
out = os.path.join(BASE, "AjieHost_v22.dll")
srcs = ["HostControl.cs", "AjieDialog.cs", "AjieRename.cs", "AjieVersion.cs", "AjieMenus.cs", "SettingsWindow.cs", "MenuEditDialog.cs", "PluginEditor.cs"]

cmd = [csc, "/nologo", "/target:library", "/platform:anycpu", "/out:" + out, "/optimize+", "/codepage:65001"]
for r in refs:
    p = os.path.join(refroot, r)
    assert os.path.exists(p), p
    cmd.append("/r:" + p)
cmd.append("/r:" + corel)
cmd += srcs

r = subprocess.run(cmd, cwd=BASE, capture_output=True)
out_txt = (r.stdout or b"").decode("gbk", "replace") + (r.stderr or b"").decode("gbk", "replace")
print("exit =", r.returncode)
if out_txt.strip():
    print(out_txt)
if r.returncode == 0:
    print("OK:", out, os.path.getsize(out), "bytes")