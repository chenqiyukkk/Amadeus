using System;
using System.IO;
using System.Globalization;
using Microsoft.Web.WebView2.Core;
using Amadeus.Media;

namespace Amadeus {
    internal sealed partial class Stage {
        // Only a pinned local document can request a verified page by index.
        // No path or file data is accepted, and the mapping is read-only to JS.
        internal static bool SheetRequest(string json,out int ticket,out int index) {
            ticket=0;index=-1;
            if(json==null || json.Length<10 || json.Length>25 || json[json.Length-1]!='"' ||
               !json.StartsWith("\"cell:",StringComparison.Ordinal))return false;
            int p=json.IndexOf(':',6);
            if(p<7 || p>15 || p+2>=json.Length || json[6]=='0')return false;
            if(!Int32.TryParse(json.Substring(6,p-6),NumberStyles.None,CultureInfo.InvariantCulture,out ticket) ||
               ticket<1)return false;
            index=FrameVault.Index("/cells/"+json.Substring(p+1,json.Length-p-2)+".webp");
            return index>=0;
        }
        void ConnectSheets(CoreWebView2 core) {
            if(!SupportsEnsemble)return;
            core.WebMessageReceived+=(s,e)=>{
                if(disposed || Paused || e.Source!=Url || core.Source!=Url || !SupportsEnsemble)return;
                int index,ticket;
                if(!SheetRequest(e.WebMessageAsJson,out ticket,out index))return;
                try {
                    using(var payload=snapshot.Vault.Page(index))
                    using(var shared=core.Environment.CreateSharedBuffer((ulong)payload.Length)){
                        using(var view=shared.OpenStream())payload.CopyTo(view);
                        core.PostSharedBufferToScript(shared,CoreWebView2SharedBufferAccess.ReadOnly,
                            "{\"ticket\":"+ticket.ToString(CultureInfo.InvariantCulture)+
                            ",\"page\":"+index.ToString(CultureInfo.InvariantCulture)+"}");
                    }
                    return;
                }catch(IOException){}
                 catch(InvalidOperationException){}
                 catch(NotSupportedException){}
                 catch(NotImplementedException){}
                 catch(UnauthorizedAccessException){}
                 catch(System.Runtime.InteropServices.COMException){}
                // The WebResourceRequested fallback uses exactly the same
                // signature and index checks. It can also serve older runtimes.
                try{
                    if(!disposed && core.Source==Url)core.PostWebMessageAsJson(
                        "{\"type\":\"sheet-retry\",\"ticket\":"+ticket.ToString(CultureInfo.InvariantCulture)+"}");
                }catch(InvalidOperationException){}
                 catch(System.Runtime.InteropServices.COMException){}
            };
        }
    }
}
