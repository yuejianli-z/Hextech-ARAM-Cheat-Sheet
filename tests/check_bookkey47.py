from pathlib import Path
import subprocess as sp, tempfile
from tests.check_registration47 import CS,DESKTOP,csc,refs
code=r'''
using System;
using System.IO;
using System.Windows;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Controls;
class BookTest {
 [STAThread] static void Main(string[] args) {
   string path=args[0];
   var s=ShortcutSettings.Load(path);
   if(s.bookKey!=192)throw new Exception("default");
   s.bookKey=75;s.Save(path);
   if(ShortcutSettings.Load(path).bookKey!=75)throw new Exception("reload");
   foreach(int k in new[]{9,16,27,37,39,0,255}) if(ShortcutSettings.AllowedBookKey(k)) throw new Exception("reserved");
   File.WriteAllText(path,"{\"playbook_key\":9}");
   if(ShortcutSettings.Load(path).bookKey!=192)throw new Exception("fallback");
   var root=(FrameworkElement)XamlReader.Parse(File.ReadAllText("desktop/RuneSkin.xaml"));
   var group=(FrameworkElement)root.FindName("GameGroup");
   for(var p=group;p!=null;p=p.Parent as FrameworkElement)p.Visibility=Visibility.Visible;
   group.Measure(new Size(640,2000));
   group.Arrange(new Rect(0,0,640,group.DesiredSize.Height));
   group.UpdateLayout();
   var bmp=new RenderTargetBitmap(640,(int)group.ActualHeight+1,96,96,PixelFormats.Pbgra32);
   var bg=new DrawingVisual();
   using(var dc=bg.RenderOpen())dc.DrawRectangle(new SolidColorBrush(Color.FromRgb(1,10,19)),null,new Rect(0,0,640,2000));
   bmp.Render(bg);bmp.Render(group);
   var enc=new PngBitmapEncoder();enc.Frames.Add(BitmapFrame.Create(bmp));
   using(var f=File.Create(args[1]))enc.Save(f);
   Console.WriteLine("book key settings and XAML passed");
 }
}'''
with tempfile.TemporaryDirectory(dir='tests') as t:
    t=Path(t).resolve()
    (t/'BookTest.cs').write_text(code,encoding='utf-8')
    sp.run(csc+['/main:BookTest','/out:'+str(t/'book.exe')]+['/r:'+x for x in refs]+[str(DESKTOP/(x+'.cs')) for x in CS]+[str(t/'BookTest.cs')],check=True)
    sp.run([str(t/'book.exe'),str(t/'settings.json'),str(Path(tempfile.gettempdir())/'hx47game.png')],check=True)
