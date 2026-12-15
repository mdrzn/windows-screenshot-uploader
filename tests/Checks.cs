using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Diagnostics;
using System.Text;
namespace ScreenshotUploader;

static class Checks
{
    [DllImport("user32.dll",CharSet=CharSet.Unicode,SetLastError=true)]
    static extern IntPtr CreateWindowStation(string name,uint flags,uint access,IntPtr security);
    [DllImport("user32.dll",SetLastError=true)] static extern bool SetProcessWindowStation(IntPtr station);
    static void Check(bool success,string name)
    {
        if(!success)throw new InvalidOperationException(name);
        Console.WriteLine("OK "+name);
    }

    [STAThread]
    public static int Main(string[] args)
    {
        if(args.Contains("--ssh-test")){
            Store.Load();
            var server=Store.ActiveServer!.Clone();
            server.Path="/tmp/suu-check-"+Guid.NewGuid().ToString("N");
            return CheckSsh(server).GetAwaiter().GetResult();
        }
        Store.Demo=true;
        if(args.Contains("--isolated")){
            var station=CreateWindowStation("suu"+Guid.NewGuid().ToString("N"),0,0xF037F,IntPtr.Zero);
            Check(station!=IntPtr.Zero && SetProcessWindowStation(station),"private clipboard station");
            using var handle=new MessageWindow();
            using var b=new Bitmap(48,24);
            using(var g=Graphics.FromImage(b))g.Clear(Color.SkyBlue);
            var png=Pictures.Encode(b);
            Check(Clip.SetText(handle.Handle,"/tmp/example.png",png),"set text and image");
            Check(Clipboard.GetText()=="/tmp/example.png" && Clipboard.ContainsImage() && Clipboard.ContainsData("PNG") && Clip.IsOwn && !Clip.HasImage,"dual formats and self suppression");
            var seq=Clip.Sequence;
            string[] paths=["/tmp/a.png","/tmp/b.png","/tmp/c.png"];
            Check(Clip.SetText(handle.Handle,string.Join("\r\n",paths),null,seq) && Clipboard.GetText().Split("\r\n").SequenceEqual(paths) && !Clipboard.ContainsImage(),"collection text only");
            Check(!Clip.SetText(handle.Handle,"stale",null,seq),"stale writer rejected");
            return 0;
        }
        ApplicationConfiguration.Initialize();
        Italian=true;
        using var img=new Bitmap(3000,300);
        using(var g=Graphics.FromImage(img)) g.Clear(Color.Orange);
        var original=Pictures.Encode(img);
        Check(Pictures.Optimize(original,0)==original,"original");
        Check(Pictures.Optimize(original,1).Length<=original.Length,"smart");
        using var reduced=Pictures.Decode(Pictures.Optimize(original,2));
        Check(reduced.Size==new Size(2560,256),"AI resize");
        var s=new Server{Host="demo",Path="/tmp"};
        var r=new Receipt(Features.Key(s),"/tmp/"+Uploader.NewName(),new string('F',64),DateTime.UtcNow.AddDays(-3));
        var f=Features.Current;
        f.Files.Add(r);
        Check(!f.Due(s,0).Any() && f.Due(s,1).Count()==1 && !f.Due(s,7).Any(),"retention age and disabled");
        Check(!Uploader.ValidReceipt(r with { Remote="/tmp/example.png"}) && !Uploader.ValidReceipt(r with {Digest="bad"}),"unmanaged paths and invalid hashes");
        s.Host="other";
        Check(!f.Due(s,1).Any(),"different server");
        using var app=new TrayApp();
        app.Run("pause"); Application.DoEvents();
        Check(app.Paused,"start paused");
        app.ToggleBatch();
        Check(!app.Paused,"temporary collection while paused");
        var binding=System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.NonPublic;
        var collection=(List<string>)typeof(TrayApp).GetField("batch",binding)!.GetValue(app)!;
        var submit=typeof(TrayApp).GetMethod("Submit",binding)!;
        var uploads=Enumerable.Range(0,3).Select(i=>(Task)submit.Invoke(app,[original,null,(uint)i,false,false,collection,null])!).ToArray();
        var wait=Stopwatch.StartNew();
        while(uploads.Any(t=>!t.IsCompleted) && wait.ElapsedMilliseconds<8000){ Application.DoEvents(); Thread.Sleep(10); }
        Check(collection.Count==3 && collection.SequenceEqual(Store.History.Take(3).Reverse().Select(u=>u.Remote)),"three queued uploads in capture order");
        app.ToggleBatch();
        Check(app.Paused,"restore pause after collection");
        using var panel=new Dashboard(app);
        panel.RefreshRows();
        panel.Opacity=0;
        typeof(TrayApp).GetField("panel",binding)!.SetValue(app,panel);
        var icon=(NotifyIcon)typeof(TrayApp).GetField("tray",binding)!.GetValue(app)!;
        Check(icon.ContextMenuStrip==null,"no classic tray menu");
        foreach(var mouse in new[]{MouseButtons.Left, MouseButtons.Right}){
            panel.Hide();
            typeof(NotifyIcon).GetMethod("OnMouseUp",binding)!.Invoke(icon,[new MouseEventArgs(mouse,1,0,0,0)]);
            Check(panel.Visible,mouse+" opens the shared dashboard");
        }
        var picker=panel.Controls.OfType<Button>().Single(b=>b.Text.StartsWith(app.ActiveLabel));
        picker.PerformClick();
        Check(panel.Controls.Find("ServerList",true).Length==1,"server picker");
        panel.Update();
        foreach(var tab in new[]{"Cronologia","Statistiche","Opzioni"}){
            var button=panel.Controls.OfType<Button>().Single(b=>b.Text==tab);
            typeof(Button).GetMethod("OnClick",System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.NonPublic)!.Invoke(button,[EventArgs.Empty]);
            using var bmp=new Bitmap(panel.Width,panel.Height);
            panel.DrawToBitmap(bmp,panel.ClientRectangle);
            bmp.Save(tab+".png",System.Drawing.Imaging.ImageFormat.Png);
        }
        using var editor=new Editor(original);
        using var toast=new Toast("Test","Example",false,null);
        Check(true,"flyouts, editor and toast");
        return 0;
    }
    static async Task<int> CheckSsh(Server server)
    {
        if(server.Port!=null || server.IdentityFile!=null || server.Target.StartsWith("-")) throw new InvalidOperationException("Requires default SSH configuration");
        var times=new List<long>();
        var paths=new List<string>();
        var sessionField=typeof(Uploader).GetField("session",System.Reflection.BindingFlags.NonPublic|System.Reflection.BindingFlags.Static)!;
        object? first=null;
        var digest="";
        using var b=new Bitmap(480,240);
        for(int i=0;i<3;i++){
            using(var g=Graphics.FromImage(b))g.Clear(Color.FromArgb(30+i,100,150));
            var png=Pictures.Encode(b);
            digest=Convert.ToHexString(SHA256.HashData(png));
            var watch=Stopwatch.StartNew();
            var path=await Uploader.Upload(server,png,Uploader.NewName());
            times.Add(watch.ElapsedMilliseconds);
            first??=sessionField.GetValue(null);Check(first!=null && ReferenceEquals(first,sessionField.GetValue(null)),"SSH session reused");
            paths.Add(path);
            Check(path.StartsWith(server.Path+"/"),"test destination");
            var receipt=new Receipt(Features.Key(server),path,digest,DateTime.UtcNow);
            if(i==0)Check(!await Uploader.Remove(server,receipt with {Digest=new string('0',64)}),"digest mismatch refused");
            Check(await Uploader.Remove(server,receipt),"remove exact test upload");
        }
        Console.WriteLine("Repeated upload timing");
        Check(paths.Distinct().Count()==3,"unique paths");
        Console.WriteLine(string.Join(" ms, ",times)+" ms");
        Uploader.Disconnect();
        var psi=new ProcessStartInfo(Path.Combine(Environment.SystemDirectory,"OpenSSH","ssh.exe")){UseShellExecute=false};
        foreach(var arg in new[]{"-T","-o","BatchMode=yes",server.Target,"rmdir -- "+server.Path})psi.ArgumentList.Add(arg);
        using var p=Process.Start(psi)!;
        await p.WaitForExitAsync();
        return p.ExitCode;
    }
}
