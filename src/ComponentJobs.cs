using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Threading;

namespace QuickDict {
    // One writer for shared runtime files. The application owns this queue, so
    // closing or rebuilding the settings window cannot lose a running task.
    sealed class ComponentJobs {
        internal delegate Task<string> Work(CancellationToken token,Action<string,double> report,Action beginWrite);
        sealed class Item {
            public string Key,Label;
            public Work Run;
        }
        readonly Queue<Item> queue=new Queue<Item>();
        readonly Dispatcher dispatcher=Dispatcher.CurrentDispatcher;
        internal Action BeforeWrite=delegate{},AfterWrite=delegate{};
        internal event Action Changed=delegate{},Progress=delegate{};
        internal string Label="",Result="";
        internal double Fraction;
        internal int Pending {get{return queue.Count;}}
        internal bool Active {get{return current!=null;}}
        internal bool Cancelling {get{return cancel!=null && cancel.IsCancellationRequested;}}
        internal object Identity {get{return current;}}
        bool writing;
        Item current;
        CancellationTokenSource cancel;
        internal bool Contains(string key){return current!=null && current.Key==key || queue.Any(x=>x.Key==key);}
        internal void Enqueue(string key,string label,Work run){
            if(Contains(key))return;
            queue.Enqueue(new Item{Key=key,Label=label,Run=run});
            if(!Active)Drain();else Changed();
        }
        internal void Cancel(){
            if(cancel==null || Cancelling)return;
            cancel.Cancel();Label="正在取消…";Progress();
        }
        void BeginWrite(){
            dispatcher.Invoke(new Action(()=>{
                cancel.Token.ThrowIfCancellationRequested();
                BeforeWrite();writing=true;Packs.Busy=true;
            }));
        }
        async void Drain(){
            while(queue.Count!=0){
                current=queue.Dequeue();
                var source=cancel=new CancellationTokenSource();
                Label=current.Label;Fraction=0;Result="";Changed();
                Action<string,double> report=(s,n)=>dispatcher.BeginInvoke(new Action(()=>{
                    if(cancel!=source || Cancelling)return;
                    Label=s;Fraction=Math.Max(0,Math.Min(1,n));Progress();
                }));
                try{
                    Result=await Task.Run(()=>current.Run(source.Token,report,BeginWrite));
                }catch(Exception ex){Result=source.IsCancellationRequested?"已取消":ex.GetBaseException().Message;}
                finally{
                    Packs.Busy=false;cancel=null;source.Dispose();
                    if(writing){writing=false;AfterWrite();}
                }
            }
            current=null;Changed();
        }
    }
}
