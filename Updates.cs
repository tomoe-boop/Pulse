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
        string stage=T("Проверка GitHub","GitHub check");
        string failed=T("Не удалось получить сведения о релизе.","Could not retrieve release details.");
        string? path=null;
        try
        {
            Status(true,T("Проверка…","Checking…"));
            using var client=new HttpClient {Timeout=TimeSpan.FromMinutes(3),MaxResponseContentBufferSize=1024*1024};
            client.DefaultRequestHeaders.UserAgent.ParseAdd("Pulse-Update/1.0");
            var token=stop.Token;
            using var check=CancellationTokenSource.CreateLinkedTokenSource(token);
            check.CancelAfter(TimeSpan.FromSeconds(20));
            using var metadata=await client.GetAsync(ReleaseInfo.Latest,check.Token);
            if(metadata.StatusCode==System.Net.HttpStatusCode.NotFound)
            {
                result=T("Стабильный релиз Pulse недоступен на GitHub (404).","Stable Pulse release unavailable on GitHub (404).");
                return;
            }
            if((int)metadata.StatusCode==429 || (int)metadata.StatusCode==403 &&
                metadata.Headers.TryGetValues("X-RateLimit-Remaining",out var limits) && limits.Contains("0"))
            {
                result=T("Лимит запросов GitHub исчерпан. Повторите позже.","GitHub rate limit reached. Try again later.");
                return;
            }
            metadata.EnsureSuccessStatusCode();
            if(metadata.RequestMessage?.RequestUri?.AbsoluteUri!=ReleaseInfo.Latest) throw new InvalidDataException();
            var json=await metadata.Content.ReadAsStringAsync(check.Token);
            failed=T("Не удалось определить версию релиза. Проверьте тег на GitHub.","Cannot identify the release version. Check the GitHub tag.");
            var release=ReleaseInfo.Parse(json,typeof(Dashboard).Assembly.GetName().Version!,version=>
                failed=T($"Доступна версия {version}. Проверьте файл установщика и SHA-256 в релизе GitHub.",
                         $"Version {version} available. Check the installer and SHA-256 in the GitHub release."));
            if(exiting || restarting) return;
            if(release==null){result=T("Установлена актуальная версия.","Up to date.");return;}
            result=T("Доступна версия ","Available version ")+release.Version;
            var idle=T("Остановите тесты, выйдите из вкладки тестов и сбросьте активный разгон.","Stop tests, leave Stress and reset active tuning.");
            if(Busy()){result+=". "+idle;return;}
            if(startup && !preferences.CheckUpdates) return;
            if(!Ask(result+"\n"+release.Url+"\n"+T("Скачать установщик?","Download installer?")+$" ({release.Size/1048576d:F1} MiB)")) return;
            stage=T("Загрузка установщика","Installer download");
            failed=T("Не удалось скачать или сохранить установщик.","Could not download or save the installer.");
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
            stage=T("Проверка файла","File verification");
            failed=T("Не удалось подтвердить размер или SHA-256 файла. Запуск отменён.","File size or SHA-256 verification failed. Launch cancelled.");
            await using var locked=File.Open(file,FileMode.Open,FileAccess.Read,FileShare.Read);
            if(locked.Length!=release.Size || !Convert.ToHexString(await SHA256.HashDataAsync(locked,token))
                .Equals(release.Digest,StringComparison.OrdinalIgnoreCase)) throw new InvalidDataException();
            if(exiting || restarting) return;
            if(Busy()){result=idle;return;}
            if(!Ask($"Pulse {release.Version} · SHA-256\n{release.Digest}\n"+
                T("Закрыть Pulse и запустить установщик?","Close Pulse and launch setup?"))) return;
            if(exiting || restarting || Busy()) return;
            stage=T("Запуск установщика","Setup launch");
            failed=T("Windows не удалось запустить установщик.","Windows could not launch setup.");
            using var wizard=Process.Start(new ProcessStartInfo(file){UseShellExecute=true}) ?? throw new IOException();
            path=null;
            restarting=true;
            tray.Exit();
        }
        catch(Exception ex)
        {
            Debug.WriteLine(ex);
            result=ex switch
            {
                OperationCanceledException => stage+T(" — истекло время ожидания."," timed out."),
                HttpRequestException { StatusCode: { } status } => $"{stage} · HTTP {(int)status}",
                HttpRequestException => stage+T(" — проверьте подключение к GitHub."," — check your connection to GitHub."),
                System.ComponentModel.Win32Exception { NativeErrorCode: 1223 } => T("Запуск отменён.","Launch cancelled."),
                _ => failed
            };
        }
        finally
        {
            if(path!=null) try { File.Delete(path); } catch(IOException) {} catch(UnauthorizedAccessException) {}
            checking=false;
            Status(false,result);
        }
    }
}
