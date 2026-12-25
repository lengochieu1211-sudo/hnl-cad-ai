using System;

namespace HNL.VXT.Core.Drafting
{
    /// <summary>One queued/modal draft operation per drawing. A stale command
    /// cannot consume the opposite request, and cancellation invalidates late results.</summary>
    public sealed class DraftRequestGate<T> where T:class
    {
        private T pending;
        private bool pendingCreate;
        private bool running;
        private long revision;
        public bool HasPending=>pending!=null;
        public bool HasActiveRequest=>pending!=null||running;

        public long Queue(T request,bool create)
        {
            if(request==null)throw new ArgumentNullException(nameof(request));
            if(HasActiveRequest)throw new InvalidOperationException("Lệnh vẽ đang thực hiện; hủy hoặc kết thúc lệnh trước.");
            unchecked{revision++;}
            pending=request;pendingCreate=create;
            return revision;
        }

        public bool TryTake(bool create,out T request,out long ticket)
        {
            ticket=revision;request=null;
            if(running||pending==null||pendingCreate!=create)return false;
            request=pending;pending=null;running=true;
            return true;
        }

        public bool IsCurrent(long ticket)=>ticket==revision&&running;
        public bool Owns(long ticket)=>ticket==revision&&HasActiveRequest;
        public void Finish(long ticket)
        {
            if(IsCurrent(ticket))running=false;
        }
        public void Cancel()
        {
            unchecked{revision++;}
            pending=null;running=false;
        }
    }
}
