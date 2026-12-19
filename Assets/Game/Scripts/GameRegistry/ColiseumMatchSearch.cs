using System;
using System.Text;
using System.Threading.Tasks;
using TMPro;
using UnityEngine;
using UnityEngine.Networking;
using UnityEngine.UI;

public sealed class ColiseumMatchSearch : MonoBehaviour
{
    public const int TimeoutSeconds = 120;
    [Serializable] private class Payload
    {
        public string protocol = FirebaseLobbyManager.Protocol;
        public string clientVersion = Application.version;
        public string serverVersion = FirebaseLobbyManager.ServerVersion;
        public string attempt, action;
    }
    [Serializable] internal class Reply { public string status = "", host = ""; public int port = 0; public string protocol, clientVersion, serverVersion; }
    internal Button control;
    private TMP_Text label;
    private string attempt;
    private double started;
    private int shown = -1;
    private bool cancelRequested;
#if UNITY_EDITOR
    // A local fixture owns these delegates for the lifetime of this menu component.
    private Func<Task<string>> testSignIn;
    private Func<string, string, string, Task<string>> testSend;
    private Func<double> testClock;

    internal void SetLocalTestQueue(Func<Task<string>> signIn,
        Func<string, string, string, Task<string>> send, Func<double> clock)
    {
        if (attempt != null) throw new InvalidOperationException("A search is already active.");
        testSignIn = signIn;
        testSend = send;
        testClock = clock;
    }
#endif

    private double QueueTime
    {
        get
        {
#if UNITY_EDITOR
            if (testClock != null) return testClock();
#endif
            return Time.realtimeSinceStartupAsDouble;
        }
    }

    private Task<string> SignInForSearch()
    {
#if UNITY_EDITOR
        if (testSignIn != null) return testSignIn();
#endif
        return SignIn();
    }

    private async Task<Reply> SendForSearch(string token, string id, string action)
    {
#if UNITY_EDITOR
        if (testSend != null) return new Reply { status = await testSend(token, id, action) };
#endif
        return await Send(token, id, action);
    }

    private static string Endpoint
    {
        get
        {
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            string local = Environment.GetEnvironmentVariable("BOUNDARY_COLISEUM_QUEUE_URL");
            if (!string.IsNullOrEmpty(local)) return local;
#endif
            return "https://us-central1-entropy-7c113.cloudfunctions.net/coliseumMatch";
        }
    }

    internal Button Build()
    {
        if (control) return control;
        var face = new GameObject("Random Match", typeof(RectTransform), typeof(Image), typeof(Button));
        face.transform.SetParent(transform,false);
        face.GetComponent<Image>().color = new Color(.035f,.09f,.14f,.98f);
        control = face.GetComponent<Button>();
        var text = new GameObject("Label", typeof(TextMeshProUGUI));
        text.transform.SetParent(face.transform,false);
        label = text.GetComponent<TMP_Text>();
        label.rectTransform.anchorMin = Vector2.zero; label.rectTransform.anchorMax = Vector2.one;
        label.rectTransform.offsetMin = label.rectTransform.offsetMax = Vector2.zero;
        UIStyle.ApplyText(label,32,Color.white,FontStyles.Bold);
        label.alignment = TextAlignmentOptions.Center;
        label.raycastTarget = false;
        label.text = "Find Match";
        control.onClick.AddListener(Press);
        return control;
    }

    private void Update()
    {
        if (attempt == null || cancelRequested || !control.interactable) return;
        int seconds = Mathf.Min(TimeoutSeconds,(int)(QueueTime-started));
        if (seconds == shown) return;
        shown = seconds;
        label.text = $"Searching… {seconds/60}:{seconds%60:00}     Cancel";
    }

    private void Press()
    {
        if (attempt != null) { cancelRequested = true; control.interactable = false; label.text="Cancelling…"; return; }
        started = QueueTime;
        attempt = Guid.NewGuid().ToString("N");
        shown = -1;
        cancelRequested = false;
        _ = Search(attempt);
    }

    private void OnDisable()
    {
        cancelRequested = true;
    }

    private static string NextAction(double elapsed, bool joined, bool cancelRequested)
    {
        if (cancelRequested) return "cancel";
        if (elapsed >= TimeoutSeconds) return "timeout";
        return joined ? "poll" : "join";
    }

    private async Task Search(string id)
    {
        string token = null;
        bool joined = false;
        int terminalRetries = 0;
        try
        {
            token = await SignInForSearch();
            if (string.IsNullOrEmpty(token)) throw new InvalidOperationException();
            while (this && attempt == id)
            {
                string action = NextAction(QueueTime - started, joined, cancelRequested);
                Reply reply;
                try
                {
                    reply = await SendForSearch(token,id,action);
                }
                catch (System.IO.IOException) when (this && attempt == id)
                {
                    // Resend the same idempotent operation after a temporary disconnect.
                    if ((action == "cancel" || action == "timeout") && ++terminalRetries > 2) throw;
                    await Task.Delay(500);
                    continue;
                }
                if (!this || attempt != id) return;
                if (reply.status == "waiting") joined = true;
                else if (reply.status == "paired")
                {
                    attempt = null;
                    if (isActiveAndEnabled)
                    {
                        label.text = "Match found";
                        GameManager.I.SetLobbyInfo("", "");
                        GameManager.I.ConnectRandomMatch(reply.host,reply.port);
                    }
                    return;
                }
                else if (reply.status == "timeout" && !cancelRequested && isActiveAndEnabled)
                {
                    attempt = null;
                    label.text = "No opponent found · Starting CPU match";
                    control.interactable = false;
                    await Task.Delay(850);
                    if (this && isActiveAndEnabled) GameManager.I.PlayCpuPractice();
                    return;
                }
                else if (reply.status != "waiting") break;
                for (int i=0; i<10 && !cancelRequested && QueueTime-started<TimeoutSeconds; i++)
                    await Task.Delay(100);
            }
            if (this) label.text = "Find Match";
        }
        catch (NotSupportedException)
        {
            if (this) label.text = "Incompatible version · Update required";
        }
        catch (Exception)
        {
            if (this) label.text = "Search unavailable · Retry";
            if (!string.IsNullOrEmpty(token))
                try { await SendForSearch(token,id,"cancel"); } catch (Exception) { /* The heartbeat lease also expires. */ }
        }
        finally
        {
            if (this && attempt == id) { attempt=null; control.interactable=true; }
        }
    }

    internal static async Task<string> SignIn()
    {
#if UNITY_EDITOR || DEVELOPMENT_BUILD
        if (Uri.TryCreate(Endpoint,UriKind.Absolute,out var endpoint) && endpoint.IsLoopback &&
            Environment.GetEnvironmentVariable("BOUNDARY_COLISEUM_EMULATOR") == "1")
        {
            using var request = new UnityWebRequest("http://127.0.0.1:19099/identitytoolkit.googleapis.com/v1/accounts:signUp?key=demo","POST");
            request.uploadHandler=new UploadHandlerRaw(Encoding.UTF8.GetBytes("{\"returnSecureToken\":true}"));
            request.downloadHandler=new DownloadHandlerBuffer();
            request.SetRequestHeader("Content-Type","application/json");
            request.timeout=5;
            await request.SendWebRequest();
            if (request.result!=UnityWebRequest.Result.Success) throw new InvalidOperationException("Local guest sign-in failed");
            return JsonUtility.FromJson<Guest>(request.downloadHandler.text).idToken;
        }
#endif
        if (!FirebaseManager.I) throw new InvalidOperationException();
        return await FirebaseManager.I.GetIdTokenAsync();
    }

    [Serializable] private class Guest { public string idToken = ""; }

    internal static async Task<Reply> Send(string token,string id,string action)
    {
        using var request = new UnityWebRequest(Endpoint,"POST");
        request.uploadHandler = new UploadHandlerRaw(Encoding.UTF8.GetBytes(JsonUtility.ToJson(new Payload{attempt=id,action=action})));
        request.downloadHandler = new DownloadHandlerBuffer();
        request.timeout = 6;
        request.SetRequestHeader("Content-Type","application/json");
        request.SetRequestHeader("Authorization","Bearer " + token);
        try { await request.SendWebRequest(); }
        catch (Exception) when (request.responseCode == 409) { throw new NotSupportedException(); }
        catch (Exception error) when (request.responseCode == 0 || request.responseCode >= 500)
        { throw new System.IO.IOException("Temporary queue connection failure",error); }
        if (request.responseCode == 409) throw new NotSupportedException();
        if (request.result != UnityWebRequest.Result.Success)
        {
            if (request.responseCode == 0 || request.responseCode >= 500)
                throw new System.IO.IOException("Temporary queue connection failure");
            throw new InvalidOperationException("Queue request rejected");
        }
        var reply = JsonUtility.FromJson<Reply>(request.downloadHandler.text);
        if (reply.status == "paired" && (!FirebaseLobbyManager.Compatible(reply.protocol, reply.clientVersion, reply.serverVersion) ||
            Application.version != FirebaseLobbyManager.ClientVersion || string.IsNullOrWhiteSpace(reply.host) ||
            reply.port < 1 || reply.port > 65535)) throw new NotSupportedException();
        return reply;
    }
}
