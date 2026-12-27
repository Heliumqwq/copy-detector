using System;
using System.Threading;

namespace CopyDetector.Services;

/// <summary>单实例控制：再次启动时通知已运行的实例打开设置窗口。</summary>
public sealed class SingleInstanceService : IDisposable
{
    private const string MutexName = "CopyDetector.SingleInstance";
    private const string ShowEventName = "CopyDetector.ShowSettings";

    private Mutex? _mutex;
    private EventWaitHandle? _showEvent;
    private Thread? _listener;
    private volatile bool _stopping;

    public bool TryAcquire()
    {
        _mutex = new Mutex(initiallyOwned: true, MutexName, out bool createdNew);
        if (!createdNew)
        {
            _mutex.Dispose();
            _mutex = null;
            return false;
        }

        return true;
    }

    /// <summary>由第二个实例调用：通知第一个实例显示设置窗口。</summary>
    public void SignalShowSettings()
    {
        for (int attempt = 0; attempt < 12; attempt++)
        {
            try
            {
                using var ev = EventWaitHandle.OpenExisting(ShowEventName);
                ev.Set();
                return;
            }
            catch (WaitHandleCannotBeOpenedException)
            {
                // 第一个实例可能还在初始化，稍等重试。
                Thread.Sleep(80);
            }
            catch
            {
                return;
            }
        }
    }

    public void StartShowSettingsListener(Action onShow)
    {
        _showEvent = new EventWaitHandle(false, EventResetMode.AutoReset, ShowEventName);
        _listener = new Thread(() =>
        {
            while (!_stopping)
            {
                if (_showEvent.WaitOne(500))
                {
                    if (_stopping)
                    {
                        break;
                    }

                    onShow();
                }
            }
        })
        {
            IsBackground = true,
            Name = "CopyDetector.InstanceListener"
        };
        _listener.Start();
    }

    public void Dispose()
    {
        _stopping = true;
        try
        {
            _showEvent?.Set();
        }
        catch
        {
            // 忽略退出阶段的信号异常。
        }

        _listener?.Join(800);
        _showEvent?.Dispose();

        if (_mutex != null)
        {
            try
            {
                _mutex.ReleaseMutex();
            }
            catch
            {
                // 忽略。
            }

            _mutex.Dispose();
            _mutex = null;
        }
    }
}
