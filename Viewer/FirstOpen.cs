using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;

namespace Photos
{
    // Start WIC on an MTA worker before loading the WinForms UI. The worker
    // produces pixels only. Window handles and painting belong to the UI thread.
    internal sealed class FirstOpen : IDisposable
    {
        public string File { get; private set; }
        public Exception Failure { get; private set; }
        public Task Ready { get; }
        Photo result;
        int abandoned;

        public FirstOpen(string path)
        {
            Ready=Task.Run(()=>
            {
                try
                {
                    File=Path.GetFullPath(path);
                    if (Volatile.Read(ref abandoned)!=0) return;
                    var photo=Photo.Load(File);
                    Interlocked.Exchange(ref result,photo);
                    // Close can race either side of the exchange. Only one
                    // caller can take ownership of the native buffer.
                    if (Volatile.Read(ref abandoned)!=0) Dispose();
                }
                catch (Exception ex) { Failure=ex; }
            });
        }

        public Photo Take()
        {
            if (!Ready.IsCompleted) throw new InvalidOperationException();
            return Interlocked.Exchange(ref result,null);
        }

        public void Dispose()
        {
            Interlocked.Exchange(ref abandoned,1);
            Interlocked.Exchange(ref result,null)?.Dispose();
        }
    }
}
