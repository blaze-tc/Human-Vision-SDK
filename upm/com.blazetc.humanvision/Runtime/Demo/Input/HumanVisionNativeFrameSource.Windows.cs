#if UNITY_EDITOR_WIN || UNITY_STANDALONE_WIN
using System;
using System.Runtime.InteropServices;
using HumanVision.Input;
using UnityEngine;

namespace HumanVision.Demo
{
    internal sealed partial class HumanVisionNativeFrameSource
    {
        private WindowsVideoNative windows;
        private Vector2Int windowsLimit;
        private bool windowsMatch;
        private string cpuStatus;
        private ulong windowsUpdates;
        private long lastFrameAge, lastPts;
        private double nextReport, lastReport = -1;
        private ulong lastCount;
        private ulong lastNativeCount;
        private int lastRendered;
        private string observedRates = "native_fresh_fps=unknown unity_render_fps=unknown";
        private double previewFps;
        private ulong uploadBytes;
        private double uploadSeconds;
        private bool importFailed;
        private ulong failedGeneration;

        internal static bool IsOriginalWindowsFrame(int width, int height, Vector2Int decoded)
        {
            return width > 0 && height > 0 && width == decoded.x && height == decoded.y;
        }

        internal void ConfigureWindows(WindowsVideoNative session, WindowsVideoSettings settings, string fallback)
        {
            windows = session;
            cpuStatus = fallback;
            if (settings.Mode == WindowsVideoAccelerationMode.LegacyCpu) return;
            windowsLimit = settings.PreviewSize == HumanVisionRtspPreviewSize.Fit1080p ? new Vector2Int(1920, 1080) :
                settings.PreviewSize == HumanVisionRtspPreviewSize.Fit720p ? new Vector2Int(1280, 720) : default;
        }

        internal string WindowsStatus()
        {
            if (windows == null) return cpuStatus ?? "";
            var size = CurrentImageSize;
            return $"{windows.Status} epoch={boundEpoch} display_id={after} display_pts_us={lastPts} preview={size.x}x{size.y} " +
                $"decode_to_delivery_us={lastFrameAge} texture_updates={windowsUpdates} texture_fps={previewFps:F2} matched={windowsMatch} " +
                $"compat_upload_bytes={uploadBytes} compat_upload_ms={uploadSeconds * 1000.0:F2} {observedRates}";
        }

        private void TickWindows()
        {
            if (!reader.TryGetState(out uint state, out _) || state != 2)
            {
                latestSlot = -1;
                foreach (var item in slots) item.Published = false;
                return;
            }

            double now = Time.realtimeSinceStartupAsDouble;
            if (now >= nextReport)
            {
                if (reader.TryGetProgress(out var sample))
                {
                    double duration = now - lastReport;
                    if (lastReport >= 0 && sample.NativeFreshFrames >= lastNativeCount && sample.Generation == boundGeneration)
                    {
                        previewFps = (windowsUpdates - lastCount) / duration;
                        observedRates = $"native_fresh_fps={(sample.NativeFreshFrames - lastNativeCount) / duration:F2} " +
                            $"unity_render_fps={(Time.renderedFrameCount - lastRendered) / duration:F2} " +
                            $"actual_backend={sample.ActualBackend} result_age_us={sample.ResultAgeMicroseconds}";
                    }
                    else observedRates = "native_fresh_fps=unknown unity_render_fps=unknown";
                    lastNativeCount = sample.NativeFreshFrames;
                    lastRendered = Time.renderedFrameCount;
                }
                lastCount = windowsUpdates;
                lastReport = now;
                nextReport = now + 2;
                Debug.Log(WindowsStatus());
            }

            if (!reader.TryGetProgress(out var progress) || progress.SourceId != windows.Key || progress.ConfigEpoch == 0) return;
            int writable = nextSlot == protectedSlot ? (nextSlot + 1) % slots.Length : nextSlot;
            int result = windows.Read(after, out var info, pinned.IsAllocated ? pinned.AddrOfPinnedObject() : IntPtr.Zero, (uint)(raw?.Length ?? 0));
            if (result == -2 && info.CpuBytes > 0 && info.CpuBytes <= 64u * 1024u * 1024u)
            {
                if (pinned.IsAllocated) pinned.Free();
                raw = new byte[info.CpuBytes];
                pinned = GCHandle.Alloc(raw, GCHandleType.Pinned);
                result = windows.Read(after, out info, pinned.AddrOfPinnedObject(), (uint)raw.Length);
            }
            if (result == 1 || result == 2 || result == -2)
            {
                // 如果所有纹理都在等待渲染完成，即使解码暂停也要继续回收。
                if (latestSlot >= 0 && slots[latestSlot].Lease != 0) windows.PollRetired();
                return;
            }
            if (result != 0) throw new InvalidOperationException($"Windows video frame error {result}. " + windows.Status);

            try
            {
                if (info.Session != windows.Key || info.Generation != progress.Generation ||
                    info.Sequence <= after || info.Sequence > long.MaxValue || info.AgeUs < 0) return;
                if (boundSource != info.Session || boundGeneration != info.Generation || boundEpoch != progress.ConfigEpoch)
                {
                    latestSlot = -1;
                    foreach (var item in slots) item.Published = false;
                    boundSource = info.Session;
                    boundGeneration = info.Generation;
                    boundEpoch = progress.ConfigEpoch;
                }

                int width = checked((int)info.Width), height = checked((int)info.Height);
                var target = slots[writable];
                bool external = info.View != IntPtr.Zero;
                target.Published = false;
                if (target.Texture != null && (target.Texture.width != width || target.Texture.height != height ||
                    external != (target.Lease != 0)))
                {
                    Destroy(target.Texture);
                    target.Texture = null;
                }
                if (external)
                {
                    if (importFailed && info.Generation == failedGeneration) return;
                    try
                    {
                        if (target.Texture == null)
                        {
                            target.Texture = Texture2D.CreateExternalTexture(width, height, TextureFormat.RGBA32, false, false, info.View);
                            target.Texture.wrapMode = TextureWrapMode.Clamp;
                            target.Texture.filterMode = FilterMode.Bilinear;
                            target.Texture.name = "HumanVision D3D11 shared";
                        }
                        else target.Texture.UpdateExternalTexture(info.View);
                    }
                    catch (Exception error)
                    {
                        importFailed = true;
                        failedGeneration = info.Generation;
                        latestSlot = -1;
                        foreach (var item in slots) item.Published = false;
                        windows.ReportImportFailure();
                        liveError = "Unity 无法导入 D3D11 纹理。 " + error.Message;
                        Debug.LogError(liveError);
                        return;
                    }
                }
                else
                {
                    // 仅明确选择的兼容传输或允许的回退会上传 CPU 数据。
                    int stride = checked(width * 4);
                    if (info.CpuBytes != checked(stride * height)) throw new InvalidOperationException("Invalid video layout.");
                    double begin = Time.realtimeSinceStartupAsDouble;
                    if (target.Texture == null)
                        target.Texture = new Texture2D(width, height, TextureFormat.RGBA32, false, false)
                            { name = "HumanVision compatible", wrapMode = TextureWrapMode.Clamp };
                    target.Texture.LoadRawTextureData(pinned.AddrOfPinnedObject(), checked((int)info.CpuBytes));
                    target.Texture.Apply(false, false);
                    uploadSeconds += Time.realtimeSinceStartupAsDouble - begin;
                    uploadBytes += info.CpuBytes;
                }

                importFailed = false;
                liveError = "";
                windows.Release(target.Lease);
                target.Lease = info.Lease;
                info.Lease = 0;
                Texture texture = external ? target.Texture : ScaleCpu(target);
                long publication = Math.Max(InputMonotonicClock.NowUs, lastPublication);
                target.Frame = new HumanVisionTextureFrame(info.Session, info.Generation, (long)info.Sequence, texture,
                    publication, info.PtsUs, 0, mirror, FrameRowOrigin.UnityBottomLeft, FrameColorSpace.Srgb,
                    FrameTimestampKind.LocalDecode, info.Sequence, Math.Max(0, publication - info.AgeUs), FrameClockDomain.InputMonotonic, 0);
                target.Published = true;
                latestSlot = writable;
                nextSlot = (writable + 1) % slots.Length;
                after = info.Sequence;
                lastPublication = publication;
                lastFrameAge = info.AgeUs;
                lastPts = info.PtsUs;
                ++windowsUpdates;
            }
            finally { windows.Release(info.Lease); }
        }

        private Texture ScaleCpu(Slot slot)
        {
            Texture input = slot.Texture;
            if (windowsMatch || windowsLimit == Vector2Int.zero ||
                input.width <= windowsLimit.x && input.height <= windowsLimit.y) return input;
            double scale = Math.Min((double)windowsLimit.x / input.width, (double)windowsLimit.y / input.height);
            int width = Math.Max(1, (int)(input.width * scale)), height = Math.Max(1, (int)(input.height * scale));
            if (slot.Scaled == null || slot.Scaled.width != width || slot.Scaled.height != height)
            {
                if (slot.Scaled != null) Destroy(slot.Scaled);
                slot.Scaled = new RenderTexture(width, height, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB)
                    { name = "HumanVision compatible preview", wrapMode = TextureWrapMode.Clamp };
            }
            var previous = RenderTexture.active;
            try { Graphics.Blit(input, slot.Scaled); }
            finally { RenderTexture.active = previous; }
            return slot.Scaled;
        }

        private void CloseWindows()
        {
            foreach (var slot in slots)
            {
                if (slot.Scaled != null) Destroy(slot.Scaled);
                if (slot.Lease == 0) continue;
                if (slot.Texture != null) Destroy(slot.Texture);
                slot.Texture = null;
                windows.Release(slot.Lease);
                slot.Lease = 0;
            }
            windows?.Dispose();
            windows = null;
        }
    }
}
#endif
