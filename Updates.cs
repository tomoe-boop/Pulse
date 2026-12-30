using System.Diagnostics;
using System.Net.Http;
using System.Security.Cryptography;

namespace Pulse;

sealed partial class Dashboard
{
    bool checking;
    async Task CheckUpdates(bool startup)
    {
        if(checking || exiting || restarting) return;
        checking=true;
        bool en=preferences.Language=="en";
        string T(string ru,string english)=>en?english:ru;
        bool Busy()=>stressPage || load!=null || cleaning || pending || tuningState?.Active==true || background;
        void Status(bool busy,string text)
        {
            if(!exiting && browser?.CoreWebView2!=null)
                LoadMessage(new {type="update-state",busy,text});
        }
        bool Ask(string text)=>MessageBox.Show(this,text,"Pulse · GitHub",MessageBoxButtons.YesNo,
            MessageBoxIcon.Question,MessageBoxDefaultButton.Button2)==DialogResult.Yes;
        string result="";
        string? path=null;
        try
        {
            Status(true,T("Проверка…","Checking…"));
            using var client=new HttpClient {Timeout=TimeSpan.FromMinutes(3),MaxResponseContentBufferSize=1024*1024};
            client.DefaultRequestHeaders.UserAgent.ParseAdd("Pulse-Update/1.0");
            var token=stop.Token;
            var json=await client.GetStringAsync($"https://api.github.com/repos/{ReleaseInfo.Repo}/releases/latest",token);
            var release=ReleaseInfo.Parse(json,typeof(Dashboard).Assembly.GetName().Version!);
            if(exiting || restarting) return;
            if(release==null){result=T("Установлена актуальная версия.","Up to date.");return;}
            result=T("Доступна версия ","Available version ")+release.Version;
            var idle=T("Остановите тесты, выйдите из вкладки тестов и сбросьте активный разгон.","Stop tests, leave Stress and reset active tuning.");
            if(Busy()){result+=". "+idle;return;}
            if(startup && !preferences.CheckUpdates) return;
            if(!Ask(result+"\n"+release.Url+"\n"+T("Скачать установщик?","Download installer?")+$" ({release.Size/1048576d:F1} MiB)")) return;
            Status(true,T("Загрузка…","Downloading…"));
            using var timeout=CancellationTokenSource.CreateLinkedTokenSource(token);
            timeout.CancelAfter(TimeSpan.FromMinutes(3));
            using var response=await client.GetAsync(release.Url,HttpCompletionOption.ResponseHeadersRead,timeout.Token);
            response.EnsureSuccessStatusCode();
            if(response.RequestMessage?.RequestUri is not {Scheme:"https",Host:"release-assets.githubusercontent.com" or "github.com"})
                throw new InvalidDataException();
            var file=Path.Combine(Path.GetTempPath(),$"Pulse-Setup-{Guid.NewGuid():N}.exe");
            await using(var output=new FileStream(file,FileMode.CreateNew,FileAccess.Write,FileShare.None,81920,true))
            {
                path=file;
                await using var input=await response.Content.ReadAsStreamAsync(timeout.Token);
                byte[] buffer=new byte[81920];
                int n;
                while((n=await input.ReadAsync(buffer,timeout.Token))>0)
                {
                    if(output.Position+n>release.Size) throw new InvalidDataException();
                    await output.WriteAsync(buffer.AsMemory(0,n),timeout.Token);
                }
            }
            await File.WriteAllTextAsync(file+":Zone.Identifier","[ZoneTransfer]\r\nZoneId=3\r\n",token);
            await using var locked=File.Open(file,FileMode.Open,FileAccess.Read,FileShare.Read);
            if(locked.Length!=release.Size || !Convert.ToHexString(await SHA256.HashDataAsync(locked,token))
                .Equals(release.Digest,StringComparison.OrdinalIgnoreCase)) throw new InvalidDataException();
            if(exiting || restarting) return;
            if(Busy()){result=idle;return;}
            if(!Ask($"Pulse {release.Version} · SHA-256\n{release.Digest}\n"+
                T("Закрыть Pulse и запустить установщик?","Close Pulse and launch setup?"))) return;
            if(exiting || restarting || Busy()) return;
            using var wizard=Process.Start(new ProcessStartInfo(file){UseShellExecute=true}) ?? throw new IOException();
            path=null;
            restarting=true;
            tray.Exit();
        }
        catch(Exception ex)
        {
            Debug.WriteLine(ex);
            result=T("Не удалось проверить версию, файл или запустить установщик.","Release check, file verification or setup launch failed.");
        }
        finally
        {
            if(path!=null) try { File.Delete(path); } catch(IOException) {} catch(UnauthorizedAccessException) {}
            checking=false;
            Status(false,result);
        }
    }
}
