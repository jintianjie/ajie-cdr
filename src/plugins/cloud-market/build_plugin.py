# -*- coding: utf-8 -*-
"""
cdrai.top 云端插件市场下载器 · 独立编译打包脚本
依赖：Windows + .NET Framework 4.8 自带 csc.exe + 已安装阿杰运行时（ajie.dll）
用法：
    python src/plugins/cloud-market/build_plugin.py
    python src/plugins/cloud-market/build_plugin.py --ajie-dir "C:\\Program Files\\Corel\\CorelDRAW Graphics Suite\\27\\Programs64\\Addons\\ajie"
输出：同目录 out/云端插件市场.json（直接导入 CDR 阿杰工具箱即可使用）
"""
import os, sys, json, glob, argparse, subprocess, io
sys.stdout = io.TextIOWrapper(sys.stdout.buffer, encoding='utf-8', errors='replace')

HERE = os.path.dirname(os.path.abspath(__file__))


def find_ajie_dir(custom):
    if custom and os.path.isfile(os.path.join(custom, 'ajie.dll')):
        return custom
    for v in ('27', '26', '25', '24'):
        base = os.path.join(r'C:\Program Files\Corel\CorelDRAW Graphics Suite', v, 'Programs64')
        cand = os.path.join(base, 'Addons', 'ajie')
        if os.path.isfile(os.path.join(cand, 'ajie.dll')):
            return cand
    matches = glob.glob(os.path.join(r'C:\Program Files\Corel', '**', 'Addons', 'ajie', 'ajie.dll'), recursive=True)
    if matches:
        return os.path.dirname(matches[0])
    raise SystemExit('未找到 ajie.dll，请用 --ajie-dir 指定 Addons\\ajie 目录')


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument('--ajie-dir', default='')
    ap.add_argument('--name', default='🌐 cdrai.top 云端插件市场')
    ap.add_argument('--version', default='2.0.2')
    args = ap.parse_args()

    xaml = open(os.path.join(HERE, 'market_xaml.xml'), encoding='utf-8').read()
    cs = open(os.path.join(HERE, 'market_code.cs'), encoding='utf-8').read()
    ajie_dir = find_ajie_dir(args.ajie_dir)
    programs_dir = os.path.dirname(os.path.dirname(os.path.dirname(ajie_dir)))  # ...\Programs64

    csc = os.path.join(os.environ.get('WINDIR', r'C:\Windows'), 'Microsoft.NET', 'Framework64', 'v4.0.30319', 'csc.exe')
    if not os.path.isfile(csc):
        csc = r'C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe'

    ref_dir = os.path.join(os.environ.get('ProgramFiles(x86)', r'C:\Program Files (x86)'),
                          r'Reference Assemblies\Microsoft\Framework\.NETFramework\v4.8')
    refs = [
        os.path.join(ajie_dir, 'ajie.dll'),
        os.path.join(ajie_dir, 'Newtonsoft.Json.dll'),
    ]
    vg = os.path.join(programs_dir, 'Assemblies', 'Corel.Interop.VGCore.dll')
    if os.path.isfile(vg):
        refs.append(vg)
    refs += [os.path.join(ref_dir, n) for n in (
        'System.Xaml.dll', 'WindowsBase.dll', 'PresentationCore.dll', 'PresentationFramework.dll')]

    out_dir = os.path.join(HERE, 'out')
    os.makedirs(out_dir, exist_ok=True)
    dll = os.path.join(out_dir, 'market_build_check.dll')
    cmd = [csc, '/nologo', '/langversion:5', '/target:library', '/out:' + dll] + ['/r:' + r for r in refs] + [os.path.join(HERE, 'market_code.cs')]
    p = subprocess.run(cmd, capture_output=True)
    if p.stdout: print(p.stdout.decode('gbk', errors='replace'))
    if p.stderr: print(p.stderr.decode('gbk', errors='replace'))
    if p.returncode != 0:
        raise SystemExit('C#5 编译失败')

    pack = {'名称': args.name, '版本': args.version, 'xaml代码': xaml, 'xaml.cs代码': cs}
    out_json = os.path.join(out_dir, '云端插件市场.json')
    with open(out_json, 'w', encoding='utf-8', newline='\n') as f:
        json.dump(pack, f, ensure_ascii=False, indent=2)
    print('编译与打包成功：%s（%d 字节）' % (out_json, os.path.getsize(out_json)))


if __name__ == '__main__':
    main()
