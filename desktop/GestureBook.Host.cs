using System;
using System.Windows.Forms;

namespace Amadeus {
    internal sealed partial class ControlWindow {
        GestureBook gestureBook;

        partial void AddGestureBook(ToolStripMenuItem library) {
            var open=library.DropDownItems.Add("动作图鉴…",null,(s,e)=>{
                if(!closed && !IsDisposed && !Disposing)BeginInvoke((Action)OpenGestureBook);
            });
            open.ToolTipText="按中日文搜索，点选一个或多个动作后顺序播放";
            library.DropDownItems.Add(new ToolStripSeparator());
        }

        void OpenGestureBook(){
            if(closed || IsDisposed || Disposing)return;
            if(gestureBook!=null && !gestureBook.IsDisposed){
                gestureBook.Activate();
                return;
            }
            if(!LibraryAvailable || !Player.SupportsEnsemble){
                NoticeLibrary("请先显示桌面，等当前操作结束后再试。");
                return;
            }
            var actor=Player;
            var dialog=new GestureBook(Cursor.Position,classicOutfit,Program.Root);
            gestureBook=dialog;
            dialog.FormClosed+=(s,e)=>{
                if(gestureBook==dialog)gestureBook=null;
                if(closed || Disposing || IsDisposed || dialog.Plan==null)return;
                if(Player!=actor || !actor.SupportsEnsemble){
                    NoticeLibrary("桌面画面已切换，请重新选择动作。");
                    return;
                }
                QueueLibrary(dialog.Plan);
            };
            try {dialog.Show(this);}
            catch(InvalidOperationException){
                gestureBook=null;dialog.Dispose();
                NoticeLibrary("图鉴暂时无法打开，可以从动作库里直接点选。");
            }
        }
    }
}
