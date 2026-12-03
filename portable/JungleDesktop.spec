from pathlib import Path
import sys
root = Path(SPECPATH)
native = root / 'native'
data = [(str(root / 'licenses'), 'licenses'), (str(root / 'install-linux-launcher.sh'), '.')]
binaries = []
linux_helper = native / 'linux' / 'jungledesktop-x11.py'
mac_helper = native / 'macos' / 'virtual-display'
if linux_helper.exists(): data.append((str(linux_helper), 'native/linux'))
if mac_helper.exists(): binaries.append((str(mac_helper), 'native/macos'))
mac_license = native / 'macos' / 'LICENSE-DeskPad.txt'
if mac_license.exists(): data.append((str(mac_license), 'licenses'))
a = Analysis([str(root / 'launcher.py')], pathex=[str(root / 'src')], binaries=binaries, datas=data,
             hiddenimports=[], hookspath=[], hooksconfig={}, runtime_hooks=[], excludes=[])
pyz = PYZ(a.pure)
exe = EXE(pyz, a.scripts, [], exclude_binaries=True, name='JungleDesktop', console=sys.platform != 'darwin')
coll = COLLECT(exe, a.binaries, a.datas, strip=False, upx=False, name='JungleDesktop')
if sys.platform == 'darwin':
    app = BUNDLE(coll, name='JungleDesktop.app', bundle_identifier='com.thegeekfreaks.JungleDesktop',
                 info_plist={'CFBundleShortVersionString': '1.0.0', 'CFBundleVersion': '1.0.0',
                             'NSHighResolutionCapable': True,
                             'NSScreenCaptureUsageDescription': 'JungleDesktop captures the selected screen region for your USB display.'})
