using System;
using System.Collections;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using UnityEngine;
using UnityEngine.Networking;

namespace LittlePlanet.PlanetSystem
{
    // Lives on Expedition, so a change of scene cannot interrupt submission.
    internal sealed class BugReports : MonoBehaviour
    {
        [Serializable] private sealed class Report
        {
            public string id, description, version, stage, role, log;
            public int players, shift;
        }
        [Serializable] private sealed class Reply { public bool ok=false; public string id=""; }

        internal const int Limit=600;
        internal string Draft="";
        internal string Status { get; private set; }="";
        internal string AcceptedId { get; private set; }
        internal bool Busy { get; private set; }
        internal string Folder { get; private set; }
        internal bool Pending { get; private set; }
        internal bool Configured => !string.IsNullOrEmpty(endpoint);
        private string endpoint,version;
        private Expedition run;
        private int frames,players=-1;
        private float maxFrame;
        private double nextSample,previous;
        private Stage? stage;

        private void Awake()
        {
            run=GetComponent<Expedition>();
            Folder=Path.Combine(Application.persistentDataPath,"BugReports");
            version=Application.version;
            if (Application.isEditor) version="editor";
            else
            {
                string folder=Path.GetFileName(Path.GetDirectoryName(Application.dataPath));
                var m=Regex.Match(folder,@"^TerraMorphing-(\d+\.\d+\.\d+)");
                if (m.Success) version=m.Groups[1].Value;
            }
            // Optional override in the player's StreamingAssets for a new deployment.
            var config=Resources.Load<TextAsset>("BugReportEndpoint");
            string url=config!=null ? config.text.Trim() : "";
            try
            {
                string file=Path.Combine(Application.streamingAssetsPath,"BugReportEndpoint.txt");
                if (File.Exists(file)) url=File.ReadAllText(file).Trim();
                Pending=FirstPending()!=null;
            }
            catch (Exception ex) when (FileError(ex)) { PlayLog.Event("reports storage unavailable"); }
            if (Regex.IsMatch(url,@"^https://script\.google\.com/macros/s/[a-zA-Z0-9_-]+/exec$")) endpoint=url;
            PlayLog.Event($"start v={version} unity={Application.unityVersion} platform={Application.platform} reports={Configured}");
        }

        private string FirstPending()
        {
            if (Directory.Exists(Folder))
                foreach (string file in Directory.EnumerateFiles(Folder,"TM-*.json"))
                    if (Regex.IsMatch(Path.GetFileName(file),@"^TM-[0-9a-f]{16}\.json$")) return file;
            return null;
        }
        private static bool FileError(Exception ex) => ex is IOException or UnauthorizedAccessException or NotSupportedException;

        private static string Role(ExpeditionLink link) => link.LobbyId==0 ? "Соло" : link.IsHost ? "Хост" : "Гость";
        private static string Scene(Stage s) => s switch {
            Stage.Hub=>"Хаб",Stage.Planet=>"Планета",Stage.End=>"Конец смены",_=>"Меню"
        };
        private void OnApplicationFocus(bool active) => PlayLog.Event("focus="+active);
        private void LateUpdate()
        {
            var link=run.Link;
            if (link==null) return;
            if (stage!=link.Target || players!=link.PlayerCount)
            {
                stage=link.Target;
                players=link.PlayerCount;
                PlayLog.Event($"stage={stage} role={Role(link)} crew={players} shift={link.Shift} seconds={link.Duration}");
            }
            double now=Time.realtimeSinceStartupAsDouble;
            float dt=(float)(now-previous);
            if (previous>0 && dt>.3f) PlayLog.Event($"slow frame {dt*1000:0}ms loading={run.Loading} focus={Application.isFocused}");
            previous=now;
            maxFrame=Mathf.Max(maxFrame,Time.unscaledDeltaTime);
            frames++;
            if (now<nextSample) return;
            if (nextSample>0)
                PlayLog.Event($"fps={frames/(now-nextSample+5):0} peak={maxFrame*1000:0}ms steam={run.Steam.IsAvailable} peers={link.ConnectedPeers.Count} left={link.Remaining:0}s");
            nextSample=now+5;
            frames=0;
            maxFrame=0;
        }

        internal void Submit()
        {
            if (Busy || string.IsNullOrWhiteSpace(Draft) || Draft.Length>Limit) return;
            AcceptedId=null;
            var link=run.Link;
            var data=new Report {
                id="TM-"+Guid.NewGuid().ToString("N").Substring(0,16),
                description=Draft.Trim(), version=version, stage=Scene(link.Target), role=Role(link),
                players=Mathf.Clamp(link.PlayerCount,1,PlanetSteamSession.PlayerLimit),shift=link.Shift,
                log=$"UTC {DateTime.UtcNow:O} | Unity {Application.unityVersion} | {Application.platform} | {SystemInfo.graphicsDeviceType} | {Screen.width}x{Screen.height} | build={Application.buildGUID}\n"+PlayLog.Snapshot()
            };
            var file=Path.Combine(Folder,data.id+".json");
            try
            {
                Directory.CreateDirectory(Folder);
                string body=JsonUtility.ToJson(data);
                File.WriteAllText(file+".tmp",body,new UTF8Encoding(false));
                File.Move(file+".tmp",file);
                Draft="";
                Pending=true;
                if (Configured) StartCoroutine(Upload(data.id,body,file));
                else Status="Отчёт сохранён на компьютере. Отправка пока не настроена.";
            }
            catch (Exception ex) when (FileError(ex)) { Status="Записать отчёт не удалось. Проверь место на диске."; }
        }

        internal void Retry()
        {
            if (Busy || !Configured) return;
            AcceptedId=null;
            try
            {
                var file=FirstPending();
                if (file==null) { Pending=false; Status="Нет ожидающих отчётов.";return; }
                if (new FileInfo(file).Length>128000) { Status="Слишком большой файл отчёта.";return; }
                StartCoroutine(Upload(Path.GetFileNameWithoutExtension(file),File.ReadAllText(file),file));
            }
            catch (Exception ex) when (FileError(ex)) { Status="Не удалось прочитать отчёт."; }
        }

        internal static bool Accepted(string response,string id)
        {
            try
            {
                var ack=JsonUtility.FromJson<Reply>(response);
                return ack!=null && ack.ok && ack.id==id;
            }
            catch (ArgumentException) { return false; }
        }

        private IEnumerator Upload(string id,string body,string file)
        {
            Busy=true;
            Status="Отправляем отчёт…";
            bool accepted=false;
            try
            {
                using var request=new UnityWebRequest(endpoint,"POST");
                request.uploadHandler=new UploadHandlerRaw(Encoding.UTF8.GetBytes(body));
                request.downloadHandler=new DownloadHandlerBuffer();
                request.SetRequestHeader("Content-Type","application/json; charset=utf-8");
                request.timeout=20;
                request.redirectLimit=3;
                yield return request.SendWebRequest();
                accepted=request.result==UnityWebRequest.Result.Success && Accepted(request.downloadHandler.text,id);
                PlayLog.Event($"report http={request.responseCode} accepted={accepted}");
                if (!accepted) yield break;
                AcceptedId=id;
                Status="Отчёт "+id+" принят. Спасибо!";
                try
                {
                    File.Delete(file);
                    Pending=FirstPending()!=null;
                }
                catch (Exception ex) when (FileError(ex)) { Status="Отчёт принят. Локальная копия осталась на диске."; }
            }
            finally
            {
                if (!accepted) Status="Нет подтверждения. Отчёт сохранён, его можно отправить повторно.";
                Busy=false;
            }
        }
    }
}
