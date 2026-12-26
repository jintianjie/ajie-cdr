# -*- coding: utf-8 -*-
"""把编译好的 ajie.dll / AjieHost.dll 部署到本机 CorelDRAW 的阿杰目录（部署前请完全退出 CorelDRAW）。"""
import os, sys, shutil, glob

def find_addon():
    for p in sorted(glob.glob(r"C:\Program Files\Corel\CorelDRAW Graphics Suite\*\Programs64\Addons\ajie"), reverse=True):
        if os.path.exists(os.path.join(p, "ajie.dll")):
            return p
    raise SystemExit("未找到已安装的 ajie 目录，请先运行安装器安装 v1.27")

def main():
    base = os.path.dirname(os.path.abspath(__file__))
    addon = find_addon()
    print("目标目录:", addon)
    for src_rel, dst_name in [(os.path.join(base, "..", "src", "runtime", "ajie.dll"), "ajie.dll"),
                              (os.path.join(base, "..", "src", "host", "AjieHost_v22.dll"), "AjieHost.dll")]:
        if os.path.exists(src_rel):
            shutil.copy2(src_rel, os.path.join(addon, dst_name))
            print("已部署:", dst_name)
        else:
            print("跳过（尚未编译）:", src_rel)

if __name__ == "__main__":
    main()
