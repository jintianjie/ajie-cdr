# -*- coding: utf-8 -*-
# 编译 ajie.dll（运行时 + 薄 SDK + 进度窗）· 自动探测本机 CorelDRAW 与 Newtonsoft.Json.dll
import subprocess, os, glob

BASE = os.path.dirname(os.path.abspath(__file__))
csc = r"C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
fw = os.path.dirname(csc)
refroot = r"C:\Program Files (x86)\Reference Assemblies\Microsoft\Framework\.NETFramework\v4.8"

def find_nj():
    for p in sorted(glob.glob(r"C:\Program Files\Corel\CorelDRAW Graphics Suite\*\Programs64\Addons\ajie\Newtonsoft.Json.dll"), reverse=True):
        if os.path.exists(p):
            return p
    raise SystemExit("未找到 Newtonsoft.Json.dll，请先安装一次阿杰完整包")

nj = find_nj()
out = os.path.join(BASE, "ajie.dll")
srcs = ["AjieRuntime.cs", "AjieSdk.cs", "AjieProgress.cs"]
refs = [
    os.path.join(fw, "System.dll"), os.path.join(fw, "System.Core.dll"),
    os.path.join(fw, "System.Xml.dll"), os.path.join(fw, "System.Xml.Linq.dll"),
    os.path.join(fw, "System.Web.Extensions.dll"), os.path.join(fw, "System.Net.Http.dll"),
    os.path.join(fw, "System.Windows.Forms.dll"), os.path.join(fw, "System.Drawing.dll"),
    os.path.join(refroot, "System.Xaml.dll"), os.path.join(refroot, "WindowsBase.dll"),
    os.path.join(refroot, "PresentationCore.dll"), os.path.join(refroot, "PresentationFramework.dll"),
    nj,
]
cmd = [csc, "/nologo", "/target:library", "/langversion:5", "/out:" + out] + ["/r:" + r for r in refs] + srcs
print("compiling ajie.dll ...")
subprocess.check_call(cmd, cwd=BASE)
print("OK ->", out)
