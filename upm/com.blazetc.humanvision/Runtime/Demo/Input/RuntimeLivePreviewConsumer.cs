using System;
using System.Runtime.InteropServices;
using System.Text;
using HumanVision.Input;
using HumanVision.Interop;
using UnityEngine;
using UnityEngine.Rendering;
namespace HumanVision.Demo
{
    internal sealed class RuntimeLivePreviewConsumer : INativeLiveConsumerApi, INativeLiveSamplingEvents
    {
        private readonly RuntimeLiveBindings api;
        private readonly HumanVisionManager manager;
        private readonly StringBuilder error = new StringBuilder(1024);
        private IntPtr consumer, renderEvent;
        private string lastError = "";
        private readonly CommandBuffer commands;
        private readonly Action record, issue;
        private readonly Func<bool> reserve;
        private int eventToRecord;
        private bool skipNext;
        private ulong visibleGeneration;
        private readonly ulong epoch;
        internal readonly ulong SourceId;
        internal RuntimeLivePreviewConsumer(HumanVisionManager owner, RuntimeLiveBindingNative binding, bool cleanupOnly = false) {
            manager = owner; SourceId = binding.SourceId; consumer = binding.Consumer;
            epoch = binding.ConfigEpoch;
            api = new RuntimeLiveBindings(binding.Api);
            if (cleanupOnly) return;
            renderEvent = api.GetRenderEventFunc();
            if (renderEvent == IntPtr.Zero) throw new NotSupportedException("Realtime preview render callback is unavailable.");
            commands = new CommandBuffer { name = "HumanVision independent live preview" };
            record = Record; reserve = Reserve; issue = Execute;
        }
        public InputSourceState State {
            get {
                if (manager == null || !manager.TryGetSourceProgress(out var source)) return InputSourceState.Opening;
                if ((InputSourceState)source.State == InputSourceState.Error) return InputSourceState.Error;
                if (source.SourceId != SourceId || source.ConfigEpoch != epoch ||
                    (visibleGeneration != 0 && source.Generation != visibleGeneration)) return InputSourceState.Reconnecting;
                return (InputSourceState)source.State;
            }
        }
        public string LastError => lastError;
        public bool TryGetGeometry(out NativeLiveGeometry geometry) {
            geometry = default; var value = new RuntimeLiveGeometryNative { Size = (uint)Marshal.SizeOf<RuntimeLiveGeometryNative>(), Version = 1 };
            int result = api.GetGeometry(consumer, ref value); if (!Ready(result)) return false;
            visibleGeneration = value.Generation;
            geometry = new NativeLiveGeometry { Generation = value.Generation, SourceWidth = value.SourceWidth, SourceHeight = value.SourceHeight,
                Width = value.Width, Height = value.Height, RotationDegrees = value.RotationDegrees, MirrorX = value.MirrorX }; return true;
        }
        public int BindTargets(IntPtr[] textures, uint width, uint height, ulong generation) {
            var value = new RuntimeLiveTargetsNative { Size = (uint)Marshal.SizeOf<RuntimeLiveTargetsNative>(), Version = 1,
                Texture0 = textures[0], Texture1 = textures[1], Texture2 = textures[2], Width = width, Height = height, TargetGeneration = generation };
            int status = api.BindTargets(consumer, ref value);
            Ready(status);
            return status;
        }
        public bool TryPoll(ulong after, out NativeLiveTextureFrame frame) {
            frame = default; var value = new RuntimeLiveFrameNative { Size = (uint)Marshal.SizeOf<RuntimeLiveFrameNative>(), Version = 1 };
            int status = api.Poll(consumer, after, ref value);
            skipNext = status == 2; // Input V1 Busy。只合并本轮普通空刷新。
            if (!Ready(status)) return false;
            frame = new NativeLiveTextureFrame { Sequence = value.Frame.Sequence, Generation = value.Frame.Generation,
                TargetGeneration = value.TargetGeneration, Slot = value.Slot, Width = value.Frame.Width, Height = value.Frame.Height,
                SourceWidth = value.SourceWidth, SourceHeight = value.SourceHeight, RotationDegrees = value.RotationDegrees, MirrorX = value.MirrorX,
                RowOrigin = value.Frame.RowOrigin, ColorSpace = value.Frame.ColorSpace, ClockId = value.Frame.ClockId, DecodedTimestampUs = value.Frame.DecodedTimestampUs,
                PtsValid = value.Frame.PtsValid, PresentationTimestampUs = value.Frame.PresentationTimestampUs }; return true;
        }
        public int ReleaseSlot(uint slot, ulong targetGeneration, ulong sequence) => api.ReleaseSlot(consumer, slot, targetGeneration, sequence);
        public int RetireTargets() { skipNext = false; return consumer == IntPtr.Zero ? 0 : api.RetireTargets(consumer); }
        public bool TargetsRetired => consumer == IntPtr.Zero || Ready(api.TargetsRetired(consumer));
        public int Close() => consumer == IntPtr.Zero ? 0 : api.Close(consumer);
        public bool TryRelease() {
            if (consumer == IntPtr.Zero) return true;
            if (!Ready(api.TryRelease(consumer))) return false;
            consumer = IntPtr.Zero; commands?.Release(); return true;
        }
        public void PumpRenderEvent() {
            if (skipNext) { skipNext = false; return; }
            QueueRenderEvent(RuntimeLiveBindings.RenderEventId);
        }
        public bool TryQueueSamplingEvent(int eventId) => QueueRenderEvent(eventId);

        private bool QueueRenderEvent(int eventId)
        {
            if (consumer == IntPtr.Zero || commands == null) return false;
            eventToRecord = eventId;
            return RecordThenReserve(record, reserve, issue);
        }
        internal static bool RecordThenReserve(Action record, Func<bool> reserve, Action issue) {
            // 先录制本地命令缓冲，录制失败不会留下未投递的原生回调。
            record();
            if (!reserve()) return false;
            issue();
            return true;
        }
        private void Record() {
            commands.Clear();
            commands.IssuePluginEventAndData(renderEvent, eventToRecord, consumer);
        }
        private bool Reserve() => Ready(api.PrepareRenderEvent(consumer));
        private void Execute() {
            // 若抛错，原生仍保留已预留的回调。只在真实回调结束后才允许下一次投递。
            Graphics.ExecuteCommandBuffer(commands);
        }
        private bool Ready(int status) {
            if (status == 0) return true;
            if (status == 1 || status == 2) return false;
            error.Length = 0; if (consumer != IntPtr.Zero) api.GetLastError(consumer, error, 1024);
            lastError = error.Length > 0 ? error.ToString() : "Realtime preview operation failed (" + status + ").";
            throw new InvalidOperationException(lastError);
        }
    }
}
