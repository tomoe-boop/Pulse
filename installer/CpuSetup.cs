using System;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Security.Cryptography;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using Microsoft.Win32;

namespace Pulse;

internal static class CpuSetup
{
    internal static void Offer()
    {
        try
        {
            using var key=Registry.LocalMachine.OpenSubKey(@"HARDWARE\DESCRIPTION\System\CentralProcessor\0");
            var cpu=key?.GetValue("ProcessorNameString") as string;
            if(string.IsNullOrWhiteSpace(cpu)) return;
            var package=CpuPackage.For(cpu);
            if(package==null || CpuPackage.InstalledApp(package.Intel)!=null) return;
            var note=package.Intel ? "Доступ к смещению напряжения зависит от XTU и BIOS." :
                "Для прямого управления из Pulse нужен Ryzen Master CLI. В обычной утилите его может не быть.";
            if(MessageBox.Show(cpu.Trim()+"\n\nСкачать "+package.Name+" ("+(package.Size/1000000)+" МБ) с "+
                new Uri(package.Url).Host+" и открыть мастер производителя?\n\n"+note+
                "\nНастройки процессора автоматически не меняются. Windows может запросить права администратора. Утилита останется на ПК при удалении Pulse.",
                "Pulse — компоненты для разгона",MessageBoxButtons.YesNo,MessageBoxIcon.Question)!=DialogResult.Yes) return;
            Install(package);
        }
        catch(Exception ex)
        {
            MessageBox.Show("Pulse установлен. Не удалось установить утилиту процессора.\n"+ex.Message+
                "\n\nОткройте «Разгон» в Pulse для повторной проверки.","Pulse",MessageBoxButtons.OK,MessageBoxIcon.Warning);
        }
    }

    static void Download(CpuPackage package,string path,IProgress<int> progress,CancellationToken cancel)
    {
        var request=(HttpWebRequest)WebRequest.Create(package.Url);
        request.UserAgent="Pulse-Setup";
        if(!package.Intel) request.Referer="https://www.amd.com/en/products/software/ryzen-master.html";
        request.Timeout=request.ReadWriteTimeout=30000;
        using var abort=cancel.Register(request.Abort);
        using var response=(HttpWebResponse)request.GetResponse();
        if(response.ResponseUri.Scheme!="https" || response.StatusCode!=HttpStatusCode.OK ||
           (response.ContentLength>=0 && response.ContentLength!=package.Size))
            throw new InvalidDataException("Сервер вернул другой файл.");
        using var input=response.GetResponseStream();
        using var output=new FileStream(path,FileMode.CreateNew,FileAccess.Write,FileShare.None);
        byte[] buffer=new byte[65536];
        int total=0,last=0;
        while(total<package.Size)
        {
            cancel.ThrowIfCancellationRequested();
            int n=input.Read(buffer,0,Math.Min(buffer.Length,package.Size-total));
            if(n==0) throw new EndOfStreamException();
            output.Write(buffer,0,n);
            total+=n;
            int value=(int)(100L*total/package.Size);
            if(value!=last) progress.Report(last=value);
        }
        if(input.ReadByte()!=-1) throw new InvalidDataException("Не совпадает размер файла.");
    }

    static void Install(CpuPackage package)
    {
        string path=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"CpuSetup-"+Guid.NewGuid().ToString("N")+".exe");
        using var cancel=new CancellationTokenSource();
        using var dialog=new Form { Text=package.Name, Width=470, Height=148, StartPosition=FormStartPosition.CenterScreen,
            FormBorderStyle=FormBorderStyle.FixedDialog, MaximizeBox=false, MinimizeBox=false };
        var bar=new ProgressBar {Left=20,Top=15,Width=410,Height=24};
        var button=new Button {Left=270,Top=53,Width=160,Height=30,Text="Отменить загрузку"};
        dialog.Controls.Add(bar);
        dialog.Controls.Add(button);
        Exception error=null;
        bool done=false;
        button.Click+=(_,__)=>dialog.Close();
        dialog.FormClosing+=(_,e)=>{if(!done){e.Cancel=true;button.Enabled=false;cancel.Cancel();}};
        dialog.Shown+=async (_,__)=>
        {
            var progress=new Progress<int>(value=>{if(!done) bar.Value=value;});
            try { await Task.Run(()=>Download(package,path,progress,cancel.Token)); }
            catch(Exception ex) {error=ex;}
            finally {done=true;dialog.Close();}
        };
        try
        {
            dialog.ShowDialog();
            if(cancel.IsCancellationRequested) return;
            if(error!=null) throw error;
            using var locked=File.Open(path,FileMode.Open,FileAccess.Read,FileShare.Read);
            using var hash=SHA256.Create();
            if(locked.Length!=package.Size || !string.Equals(BitConverter.ToString(hash.ComputeHash(locked)).Replace("-",""),
                    package.Digest,StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("Не совпадает SHA-256. Запуск отменён.");
            using var wizard=Process.Start(new ProcessStartInfo(path){UseShellExecute=true,Verb="runas"});
            wizard.WaitForExit();
            if(wizard.ExitCode==3010 || wizard.ExitCode==1641)
                MessageBox.Show("Для подключения утилиты перезагрузите компьютер.","Pulse");
            else if(wizard.ExitCode!=0 && wizard.ExitCode!=1602)
                throw new InvalidOperationException("Код завершения мастера "+wizard.ExitCode);
        }
        finally { File.Delete(path); }
    }
}
