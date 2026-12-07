// Spike driver (bước 0): runs the word-frame probe on a background thread after
// a click-to-listen session starts, then shows the frames on the click-through
// overlay. Never touches the speak chain — the probe runs after SpeakAsync
// returned, and a probe failure only logs. Always-on in this spike build (the
// measurement instrument); step 1 gates it to the overlay session lifecycle.

using System.Drawing;
using System.Threading;
using Microsoft.UI.Dispatching;
using TransPeek.Interop;

namespace TransPeek.OnPage;

public sealed class OnPageSpike
{
    // Cap on the probed words per session (a long paragraph would otherwise
    // flood the log and the overlay).
    private const int MaxWords = 60;

    private readonly DispatcherQueue? _uiQueue;
    private OnPageHighlightOverlay? _overlay;
    private int _probeRunning;

    public OnPageSpike()
        => _uiQueue = DispatcherQueue.GetForCurrentThread();

    // Fire-and-forget probe for the paragraph just spoken: probe off the UI
    // thread (UIA can block), then draw on it. A probe already running is
    // skipped — a new session replaces it on its next start.
    public void RunAsync(string spokenText, (int X, int Y) point, Rectangle paragraphRect)
    {
        OnPageSpikeLog.AppendLine($"[Spike] run len={spokenText.Length} point=({point.X},{point.Y})");
        if (Interlocked.Exchange(ref _probeRunning, 1) == 1)
        {
            OnPageSpikeLog.AppendLine("[Spike] probe busy, skipped");
            return;
        }
        _ = Task.Run(() =>
        {
            try
            {
                var result = WordFrameProbe.Probe(point, paragraphRect, MaxWords);
                if (result is null)
                    return;
                _uiQueue?.TryEnqueue(() => ShowResult(result));
            }
            catch (Exception ex)
            {
                OnPageSpikeLog.AppendLine($"[Spike] probe failed: {ex.GetType().Name} {ex.Message}");
            }
            finally
            {
                Interlocked.Exchange(ref _probeRunning, 0);
            }
        });
    }

    // Hide the overlay (session ended — natural end, stop, or a new session).
    public void Hide()
    {
        _uiQueue?.TryEnqueue(() => _overlay?.HideOverlay());
    }

    private void ShowResult(WordProbeResult result)
    {
        try
        {
            _overlay ??= new OnPageHighlightOverlay();
            var cx = result.ParagraphRect.X + result.ParagraphRect.Width / 2;
            var cy = result.ParagraphRect.Y + result.ParagraphRect.Height / 2;
            var monitor = WindowHelpers.MonitorBounds(cx, cy);
            _overlay.ShowFrames(result.Words, new Rectangle(monitor.X, monitor.Y, monitor.Width, monitor.Height));
            OnPageSpikeLog.AppendLine($"[Spike] overlay shown words={result.Words.Count} degraded={result.DegradedCount} monitor=({monitor.X},{monitor.Y},{monitor.Width}x{monitor.Height})");
        }
        catch (Exception ex)
        {
            OnPageSpikeLog.AppendLine($"[Spike] show failed: {ex.GetType().Name} {ex.Message}");
        }
    }
}
