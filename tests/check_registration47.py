from pathlib import Path
import subprocess as sp,os,tempfile
from build_standalone import CS,DESKTOP
system=Path(os.environ['SystemRoot'])
framework=system/'Microsoft.NET/Framework64/v4.0.30319'
metadata=system/'System32/WinMetadata'
refs=['System.Web.Extensions.dll','System.Windows.Forms.dll','System.Drawing.dll','System.Runtime.Serialization.dll','System.Xaml.dll','System.IO.Compression.dll']
refs.extend(str(framework/'WPF'/(x+'.dll')) for x in ('WindowsBase','PresentationCore','PresentationFramework','WindowsFormsIntegration'))
refs.append(str(framework/'System.Runtime.dll'))
refs.extend(str(metadata/('Windows.'+x+'.winmd')) for x in ('UI','Data','Foundation'))
csc=[str(framework/'csc.exe'),'/nologo','/codepage:65001','/nowarn:0649','/platform:x64']
with tempfile.TemporaryDirectory(dir='tests') as t:
 t=Path(t).resolve()
 sp.run(csc+['/target:winexe','/out:'+str(t/'compile.exe')]+['/r:'+x for x in refs]+[str(DESKTOP/(x+'.cs')) for x in CS],check=True)
 print('full desktop compiled')
 s=(DESKTOP/'Uninstall.cs').read_text('utf-8-sig')
 body=s[s.index('    static bool OwnedRemoval'):s.index('    static void CheckRemoval')]
 assert 'VerifyRemovalEntry()' in (DESKTOP/'LeagueLinkSetup.cs').read_text('utf-8-sig').split('static void RetireIfCommitted')[1].split('commit();')[0]
 code=r'''
using RegistryKey=Key;using System;using System.IO;using System.Threading;using System.Collections.Generic;
class Key:IDisposable {
 public Dictionary<string,object> m=new Dictionary<string,object>();
 public int SubKeyCount; public int ValueCount{get{return m.Count;}}
 public object GetValue(string n){return m.ContainsKey(n)?m[n]:null;}
 public void SetValue(string n,object v,object kind=null){if(Registry.deny)throw new UnauthorizedAccessException();m[n]=v;}
 public void Dispose(){}
}
class Registry{
 public static Registry CurrentUser=new Registry();public static bool deny;
 public Key app=new Key(),prefs=new Key();
 public Key CreateSubKey(string k){return app;}
 public Key OpenSubKey(string k){return k=="prefs"?prefs:(app.ValueCount==0?null:app);}
}
enum RegistryValueKind{DWord}
class Program{
 const string SettingsMutex=null,RemoveKey="app",PreferenceKey="prefs",VerifiedDesktop="v",RemoveOwner="owner",ShortcutName="海斗小抄",AppDir=@"X:\test\0.2.47",Installed=AppDir+@"\main.exe";
 static bool IsManagedDesktop=true;
 static bool NewerInstalled(){return false;}
 static bool Enter(Mutex m,int n){return m.WaitOne(n);}
 public static void Log(string s){}
''' + body + r'''
 static void Check(bool ok,string name){if(!ok){Console.WriteLine("failed "+name);Environment.Exit(1);}Console.WriteLine(name);}
 static void Main(){
 var r=Registry.CurrentUser;
 Check(!EnsureRemovalEntry(),"unconfirmed installation blocked");
 r.prefs.SetValue("v","0.2.47");
 r.app.SetValue("Owner","other");Check(!EnsureRemovalEntry()&&r.app.ValueCount==1,"foreign key preserved");r.app.m.Clear();
 r.app.SubKeyCount=1;Check(!EnsureRemovalEntry()&&r.app.ValueCount==0,"foreign subtree preserved");r.app.SubKeyCount=0;
 Check(EnsureRemovalEntry(),"clean registration");
 r.app.m.Clear();r.app.SetValue("Owner",RemoveOwner);
 Check(EnsureRemovalEntry(),"interrupted first registration repaired");
 r.app.SetValue("DisplayName","other");
 Check(!EnsureRemovalEntry() && (string)r.app.GetValue("DisplayName")=="other","conflicting name preserved");
 r.app.SetValue("DisplayName",ShortcutName);
 r.prefs.SetValue("v","0.2.48");
 Check(!EnsureRemovalEntry(),"superseded installation blocked");
 r.prefs.SetValue("v","0.2.47");
 foreach(var n in new[]{"DisplayVersion","DisplayIcon","InstallLocation","UninstallString","Publisher","NoModify","NoRepair"}){
 r.app.SetValue(n,"old");Registry.deny=true;Check(!EnsureRemovalEntry()&&!VerifyRemovalEntry(),n+" blocked on denied write");
 Registry.deny=false;Check(EnsureRemovalEntry() && VerifyRemovalEntry(),n+" repaired on retry");
 }
 }
}'''
 (t/'test.cs').write_text(code,'utf-8-sig')
 sp.run(csc+['/out:'+str(t/'test.exe'),str(t/'test.cs')],check=True)
 sp.run([str(t/'test.exe')],check=True)
