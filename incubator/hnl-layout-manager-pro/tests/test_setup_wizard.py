"""Ensure the modern shell does not become a second install/uninstall engine."""
from pathlib import Path
import unittest
R=Path(__file__).resolve().parents[1]
I=(R/'installer/HNL.Layout.Universal.Setup.iss').read_text(encoding='utf-8-sig')
P=(R/'scripts/Pack-Offline.py').read_text(encoding='utf-8-sig')
G=(R/'installer/setup_windows.go').read_text(encoding='utf-8-sig')
D=(R/'installer/detect_windows.go').read_text(encoding='utf-8-sig')
M=(R/'installer/detect.go').read_text(encoding='utf-8-sig')
class SetupWizard(unittest.TestCase):
    def test_same_native_shell(self):
        for s in ('WizardStyle=modern','WizardSmallImageFile=assets\\HNL-Layout-Small.bmp','SetupIconFile=assets\\HNL-Layout.ico'):
            self.assertIn(s,I)
    def test_scope(self):
        for s in ('PrivilegesRequired=admin','CreateAppDir=yes','Uninstallable=yes','CreateUninstallRegKey=yes','CloseApplications=no','RestartApplications=no','Flags: dontcopy nocompression'):
            self.assertIn(s,I)
        for s in ('[InstallDelete]','[UninstallDelete]','DelTree(','[Run]','[Registry]','PrivilegesRequired=lowest'):
            self.assertNotIn(s,I)
    def test_consent_and_error(self):
        self.assertIn('Result := not WizardSilent',I)
        self.assertIn("Exec(HelperExe, SelectedArgs,",I)
        self.assertIn('else if Code <> 0 then',I)
        self.assertIn('if (CurPageID = wpFinished) and InstallSucceeded',I)
        self.assertIn('if msg("Cài bản TEST cho:',G)
        self.assertIn('Cancelled; nothing installed',G)
    def test_hash_before_execute(self):
        x=I.index("function PrepareToInstall")
        self.assertLess(I.index('GetSHA256OfFile(HelperExe)',x),I.index("Exec(HelperExe, SelectedArgs,",x))
        self.assertIn('helper_bytes.find(blob)',P)
        self.assertIn('GetSHA256OfFile(HelperExe)',I)
        self.assertIn('raw_helper_offset',P)
    def test_gui_subsystem(self):
        self.assertIn('-ldflags=-H=windowsgui',P)
        self.assertIn('peoff+68',P)
        self.assertIn('CreationFlags: 0x08000000',G)
    def test_real_detection_and_preview(self):
        for x in ('HKLM64','HKCU64','HKLM32','HKCU32','AcadLocation','InstallLocation','CreateInputFilePage','CreateInputOptionPage','ShouldSkipPage','ModePage.Values[0] := True','ScanPlan(\'\')','--inspect-report','WizardForm.NextButton.Enabled := PlanAllowed'):
            self.assertIn(x,I)
        for x in ('acadIdentity','targetFromManagedIdentities','GetAssemblyName','sdkDLLNames','ProgramW6432','sameDirectory'):
            self.assertIn(x,D)
        self.assertIn('if inspect {',G)
        self.assertIn('existingOwnedBundle',G)
        self.assertIn('Backups',G)
        self.assertIn('legacyOwnedBundle',G)
        self.assertNotIn('ExecAsOriginalUser',I)
        self.assertNotIn('--report-profile',I)
        self.assertNotIn('OriginalProfile',I)
        self.assertNotIn('--original-profile',M)
        self.assertIn('verifiedInteractiveProfile(log)',G)
        self.assertIn('CurUninstallStepChanged',I)
        self.assertIn('--uninstall',I)
        self.assertIn('HNL Tool\\Layout Manager Pro TEST',I)
        self.assertIn('Manual Browse',M)
    def test_existing_guards(self):
        for s in ('noCAD()','checkedDLL(payload, entry)','existsBundle(p.dest)','os.Rename(p.stage,p.dest)','Autodesk DLL copy blocked','Previous generic HNL Layout bundle exists'):
            self.assertIn(s,G)
if __name__=='__main__':unittest.main(verbosity=2)
