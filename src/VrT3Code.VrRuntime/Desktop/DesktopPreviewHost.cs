using System.Diagnostics;
using System.Windows.Forms;
using VrT3Code.Domain.Ports;

namespace VrT3Code.VrRuntime.Desktop;

/// <summary>
/// Interactive 60fps desktop preview host running on an STA WinForms message loop.
/// </summary>
public sealed class DesktopPreviewHost : IOverlayRuntimeHost
{
    private readonly string _windowTitle;

    public DesktopPreviewHost(string windowTitle = "T3 Code VR Wrist Controller")
    {
        _windowTitle = windowTitle;
    }

    public string ModeName => "Desktop Preview Window";

    public Task RunAsync(
        Func<float, long, IOverlayFrameSink, ValueTask> onTick,
        Action<PanelPointerInput> onPointerInput,
        CancellationToken cancellationToken)
    {
        var completion = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

        var uiThread = new Thread(() =>
        {
            try
            {
                Application.SetHighDpiMode(HighDpiMode.PerMonitorV2);
                Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);

                using var form = new DesktopPreviewForm(_windowTitle, onPointerInput);
                var sink = new DesktopFrameSink(form);
                var clock = Stopwatch.StartNew();
                long lastMs = 0;

                using var timer = new System.Windows.Forms.Timer { Interval = 16 };
                bool tickRunning = false;

                timer.Tick += async (_, _) =>
                {
                    if (tickRunning || form.IsDisposed)
                    {
                        return;
                    }

                    if (cancellationToken.IsCancellationRequested)
                    {
                        form.Close();
                        return;
                    }

                    tickRunning = true;
                    try
                    {
                        long nowMs = clock.ElapsedMilliseconds;
                        float dt = Math.Clamp((nowMs - lastMs) / 1000f, 0.001f, 0.1f);
                        lastMs = nowMs;
                        await onTick(dt, nowMs, sink);
                    }
                    finally
                    {
                        tickRunning = false;
                    }
                };

                using CancellationTokenRegistration reg = cancellationToken.Register(() =>
                {
                    if (!form.IsDisposed && form.IsHandleCreated)
                    {
                        try
                        {
                            form.BeginInvoke(form.Close);
                        }
                        catch
                        {
                            // Form already closing.
                        }
                    }
                });

                form.Shown += (_, _) => timer.Start();
                form.FormClosing += (_, _) => timer.Stop();

                Application.Run(form);
                completion.TrySetResult();
            }
            catch (Exception ex)
            {
                completion.TrySetException(ex);
            }
        });

        uiThread.SetApartmentState(ApartmentState.STA);
        uiThread.IsBackground = false;
        uiThread.Name = "VrT3Code.DesktopPreview";
        uiThread.Start();

        return completion.Task;
    }

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    private sealed class DesktopFrameSink : IOverlayFrameSink
    {
        private readonly DesktopPreviewForm _form;

        public DesktopFrameSink(DesktopPreviewForm form)
        {
            _form = form;
        }

        public void SubmitTopBar(FrameBufferView frame, float alpha)
        {
            _form.SubmitTopBar(frame);
        }

        public void SubmitBottomDrawer(FrameBufferView frame, float alpha, bool visible)
        {
            _form.SubmitDrawer(frame, visible);
        }
    }
}
