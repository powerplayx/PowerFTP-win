using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace PowerFTP
{
    public enum TransferKind
    {
        UploadFile,
        DownloadFile,
        UploadDirectory,
        DownloadDirectory
    }

    public enum TransferStatus
    {
        Queued,
        Running,
        Completed,
        Failed,
        Canceled
    }

    public sealed class TransferJob
    {
        public int Id;
        public TransferKind Kind;
        public string DisplayName = "";
        public string LocalPath = "";
        public string RemotePath = "";
        public long TotalBytes;
        public long BytesDone;
        public long BytesAtStart;
        public TransferStatus Status;
        public string Error = "";
        public string CurrentItem = "";
        public int FilesDone;
        public int FilesTotal;
        public DateTime StartedAtUtc;
        public DateTime FinishedAtUtc;
        internal CancellationTokenSource Cancellation;

        public bool IsDirectory
        {
            get { return Kind == TransferKind.UploadDirectory || Kind == TransferKind.DownloadDirectory; }
        }

        public bool IsUpload
        {
            get { return Kind == TransferKind.UploadFile || Kind == TransferKind.UploadDirectory; }
        }

        public TransferStatus StatusSnapshot
        {
            get { return Status; }
        }

        public TransferJob Snapshot()
        {
            TransferJob copy = new TransferJob();
            copy.Id = Id;
            copy.Kind = Kind;
            copy.DisplayName = DisplayName;
            copy.LocalPath = LocalPath;
            copy.RemotePath = RemotePath;
            copy.TotalBytes = TotalBytes;
            copy.BytesDone = BytesDone;
            copy.BytesAtStart = BytesAtStart;
            copy.Status = Status;
            copy.Error = Error;
            copy.CurrentItem = CurrentItem;
            copy.FilesDone = FilesDone;
            copy.FilesTotal = FilesTotal;
            copy.StartedAtUtc = StartedAtUtc;
            copy.FinishedAtUtc = FinishedAtUtc;
            return copy;
        }

        public string DescribeDirectoryProgress()
        {
            string text = (IsUpload ? "Uploading " : "Downloading ") + DisplayName + " (" + FilesDone + "/" + FilesTotal + ")";
            if (!string.IsNullOrEmpty(CurrentItem)) text += " - " + CurrentItem;
            return text;
        }
    }

    /// <summary>
    /// A pair of background workers process uploads and downloads in FIFO order.
    /// File-level concurrency is shared with the FTP client so at most two files
    /// transfer at a time. UI code polls snapshots on a timer.
    /// </summary>
    public sealed class TransferQueue
    {
        private const int MaxParallelJobs = 2;

        private readonly object _sync = new object();
        private readonly List<TransferJob> _jobs = new List<TransferJob>();
        private readonly Queue<TransferJob> _pending = new Queue<TransferJob>();
        private readonly Func<FtpClientService> _clientProvider;
        private bool _running;
        private int _workerCount;
        private int _nextId = 1;
        private int _completedInBatch;
        private int _failedInBatch;
        private int _canceledInBatch;
        private int _completionSerial;
        private int _lastBatchCompleted;
        private int _lastBatchFailed;
        private int _lastBatchCanceled;

        public TransferQueue(Func<FtpClientService> clientProvider)
        {
            _clientProvider = clientProvider;
        }

        public int CompletedInBatch
        {
            get { lock (_sync) { return _completedInBatch; } }
        }

        public int FailedInBatch
        {
            get { lock (_sync) { return _failedInBatch; } }
        }

        public int CompletionSerial
        {
            get { lock (_sync) { return _completionSerial; } }
        }

        public int LastBatchCompleted
        {
            get { lock (_sync) { return _lastBatchCompleted; } }
        }

        public int LastBatchFailed
        {
            get { lock (_sync) { return _lastBatchFailed; } }
        }

        public int LastBatchCanceled
        {
            get { lock (_sync) { return _lastBatchCanceled; } }
        }

        public bool IsBusy
        {
            get
            {
                lock (_sync)
                {
                    return _running || _pending.Count > 0;
                }
            }
        }

        public TransferJob Enqueue(TransferKind kind, string localPath, string remotePath, string displayName, long totalBytes)
        {
            lock (_sync)
            {
                if (!_running)
                {
                    _completedInBatch = 0;
                    _failedInBatch = 0;
                    _canceledInBatch = 0;
                }

                TransferJob job = new TransferJob();
                job.Id = _nextId++;
                job.Kind = kind;
                job.LocalPath = localPath ?? "";
                job.RemotePath = remotePath ?? "";
                job.DisplayName = displayName ?? "";
                job.TotalBytes = totalBytes > 0 ? totalBytes : 0;
                job.Status = TransferStatus.Queued;
                _jobs.Add(job);
                _pending.Enqueue(job);

                if (!_running)
                {
                    _running = true;
                }
                EnsureWorkersLocked();
                return job.Snapshot();
            }
        }

        public List<TransferJob> GetSnapshot()
        {
            lock (_sync)
            {
                List<TransferJob> result = new List<TransferJob>(_jobs.Count);
                for (int i = 0; i < _jobs.Count; i++) result.Add(_jobs[i].Snapshot());
                return result;
            }
        }

        public TransferJob GetCurrent()
        {
            lock (_sync)
            {
                for (int i = 0; i < _jobs.Count; i++)
                {
                    if (_jobs[i].Status == TransferStatus.Running) return _jobs[i].Snapshot();
                }
                return null;
            }
        }

        public void CancelCurrent()
        {
            CancellationTokenSource cts = null;
            lock (_sync)
            {
                for (int i = 0; i < _jobs.Count; i++)
                {
                    if (_jobs[i].Status == TransferStatus.Running)
                    {
                        cts = _jobs[i].Cancellation;
                        break;
                    }
                }
            }
            if (cts != null)
            {
                try { cts.Cancel(); } catch (ObjectDisposedException) { }
            }
        }

        public int RetryFailed()
        {
            int retried = 0;
            lock (_sync)
            {
                foreach (TransferJob job in _jobs)
                {
                    if (job.Status != TransferStatus.Failed) continue;
                    job.Status = TransferStatus.Queued;
                    job.Error = "";
                    job.BytesDone = 0;
                    job.BytesAtStart = 0;
                    job.CurrentItem = "";
                    job.FilesDone = 0;
                    job.FilesTotal = 0;
                    job.StartedAtUtc = DateTime.MinValue;
                    job.FinishedAtUtc = DateTime.MinValue;
                    _pending.Enqueue(job);
                    retried++;
                }

                if (retried > 0 && !_running)
                {
                    _completedInBatch = 0;
                    _failedInBatch = 0;
                    _canceledInBatch = 0;
                    _running = true;
                }
                if (retried > 0) EnsureWorkersLocked();
            }
            return retried;
        }

        public void ClearFinished()
        {
            lock (_sync)
            {
                for (int i = _jobs.Count - 1; i >= 0; i--)
                {
                    TransferStatus status = _jobs[i].Status;
                    if (status == TransferStatus.Completed || status == TransferStatus.Failed || status == TransferStatus.Canceled)
                    {
                        _jobs.RemoveAt(i);
                    }
                }
            }
        }

        private void EnsureWorkersLocked()
        {
            if (_pending.Count == 0) return;
            int start = Math.Min(MaxParallelJobs - _workerCount, _pending.Count);
            for (int i = 0; i < start; i++)
            {
                _workerCount++;
                Task.Factory.StartNew(
                    delegate { WorkerLoop(); },
                    CancellationToken.None,
                    TaskCreationOptions.LongRunning,
                    TaskScheduler.Default);
            }
        }

        private void WorkerLoop()
        {
            while (true)
            {
                TransferJob job;
                lock (_sync)
                {
                    if (_pending.Count == 0)
                    {
                        _workerCount--;
                        if (_workerCount == 0)
                        {
                            _running = false;
                            _lastBatchCompleted = _completedInBatch;
                            _lastBatchFailed = _failedInBatch;
                            _lastBatchCanceled = _canceledInBatch;
                            _completionSerial++;
                        }
                        break;
                    }
                    job = _pending.Dequeue();
                    job.Status = TransferStatus.Running;
                    job.StartedAtUtc = DateTime.UtcNow;
                    job.FinishedAtUtc = DateTime.MinValue;
                    job.Error = "";
                    job.CurrentItem = "";
                    job.FilesDone = 0;
                    job.FilesTotal = 0;
                    job.BytesAtStart = job.BytesDone;
                    job.Cancellation = new CancellationTokenSource();
                }

                CancellationToken token = CancellationToken.None;
                try
                {
                    token = job.Cancellation.Token;
                    FtpClientService client = _clientProvider == null ? null : _clientProvider();
                    if (client == null) throw new InvalidOperationException("No active FTP connection is available. Connect to the site and retry the transfer.");

                    Action<long> bytes = delegate(long count)
                    {
                        lock (_sync) { job.BytesDone += count; }
                    };
                    Action<string> currentItem = delegate(string name)
                    {
                        lock (_sync) { job.CurrentItem = name ?? ""; }
                    };
                    Action<int, int> fileProgress = delegate(int completed, int total)
                    {
                        lock (_sync)
                        {
                            job.FilesTotal = total;
                            if (completed > job.FilesDone) job.FilesDone = completed;
                        }
                    };

                    switch (job.Kind)
                    {
                        case TransferKind.UploadFile:
                            client.UploadFile(job.LocalPath, job.RemotePath, bytes, token);
                            break;
                        case TransferKind.DownloadFile:
                            client.DownloadFile(job.RemotePath, job.LocalPath, bytes, token);
                            break;
                        case TransferKind.UploadDirectory:
                            client.UploadDirectory(job.LocalPath, job.RemotePath, bytes, currentItem, fileProgress, token);
                            break;
                        case TransferKind.DownloadDirectory:
                            client.DownloadDirectory(job.RemotePath, job.LocalPath, bytes, currentItem, fileProgress, token);
                            break;
                        default:
                            throw new InvalidOperationException("Unknown transfer type.");
                    }

                    lock (_sync)
                    {
                        job.Status = TransferStatus.Completed;
                        job.FinishedAtUtc = DateTime.UtcNow;
                        job.CurrentItem = "";
                        _completedInBatch++;
                    }
                }
                catch (OperationCanceledException)
                {
                    lock (_sync)
                    {
                        job.Status = TransferStatus.Canceled;
                        job.FinishedAtUtc = DateTime.UtcNow;
                        job.CurrentItem = "";
                        job.Error = "";
                        _canceledInBatch++;
                    }
                }
                catch (Exception ex)
                {
                    lock (_sync)
                    {
                        job.Status = TransferStatus.Failed;
                        job.FinishedAtUtc = DateTime.UtcNow;
                        job.CurrentItem = "";
                        job.Error = string.IsNullOrWhiteSpace(ex.Message) ? ex.GetType().Name : ex.Message;
                        _failedInBatch++;
                    }
                }
                finally
                {
                    lock (_sync)
                    {
                        if (job.Cancellation != null)
                        {
                            job.Cancellation.Dispose();
                            job.Cancellation = null;
                        }
                    }
                }
            }
        }
    }
}
