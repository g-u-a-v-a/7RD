using System;
using System.Linq;

namespace WhaleDesk {
 internal static class DocumentMove {
  static readonly MoveJournal journal=new MoveJournal("DocumentMoves",DocumentPlan.ValidTarget,"整理檔案",reportSuccess:true);
  internal static MoveHistory History(){return journal.History();}
  internal static ScreenshotResult Restore(MoveHistoryItem selected){return journal.Restore(selected);}
  internal static ScreenshotBatch Prepare(DocumentPlan plan){
   var entries=plan.Items.Where(i=>i.Selected).Select(i=>new ScreenshotEntry{
    Relative=i.Relative,Target=i.Target,Bytes=i.Bytes,UtcTicks=i.Modified.ToUniversalTime().Ticks,
    Digest=i.Digest,FileId=i.FileId
   }).ToArray();
   if(entries.Length==0)throw new InvalidOperationException("請先勾選要搬移的文件。");
   return new ScreenshotBatch{Root=plan.Root,Entries=entries};
  }
  internal static ScreenshotBatch Last(){return journal.Last();}
  internal static ScreenshotResult Run(ScreenshotBatch request,bool undo){return journal.Run(request,undo);}
 }
}
