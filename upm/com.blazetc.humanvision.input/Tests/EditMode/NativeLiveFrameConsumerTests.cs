using System;
using System.Collections.Generic;
using HumanVision.Input;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Experimental.Rendering;
namespace HumanVision.Input.Tests
{
public sealed class NativeLiveFrameConsumerTests
{
private sealed class Fence : ILiveSamplingFence, ISourceCopyFence
{
 internal bool Complete = true, Retry;
 internal int Arms;
 internal Func<bool> Submit;
 public bool TrySubmit() { ++Arms; return Submit == null || Submit(); }
 public LiveSamplingResult Poll() => Retry ? LiveSamplingResult.Retry : Complete ? LiveSamplingResult.Complete : LiveSamplingResult.Pending;
 public bool IsComplete => Complete;
 public void Dispose() { }
}
private sealed class Backend:INativeLiveConsumerApi {
 internal ulong SourceSequence,Generation=1,Target,Clock=42;internal uint Color=1;internal int BindCount,CloseCount,Pumps,Callbacks;internal bool DeferCallbacks;internal bool Retiring,Closed,Released,FailBind;
 internal readonly bool[] Held=new bool[3],Ready=new bool[3];internal readonly NativeLiveTextureFrame[] Frames=new NativeLiveTextureFrame[3];internal int next;
 internal readonly List<ulong> ReleasedSequences=new List<ulong>();
 public InputSourceState State=>InputSourceState.Streaming;public string LastError=>"";
 internal uint TargetWidth = 2;
 internal ulong FirstBind;
 internal bool NoGeometry,Idle,BusyRelease,AlwaysBusyRelease,BusyBind,ThrowClose;
 internal int HeldCount => (Held[0] ? 1 : 0) + (Held[1] ? 1 : 0) + (Held[2] ? 1 : 0);
 public bool TryGetGeometry(out NativeLiveGeometry g){g=new NativeLiveGeometry{Generation=Generation,SourceWidth=1920,SourceHeight=1080,Width=TargetWidth,Height=2};return !NoGeometry;}
 public int BindTargets(IntPtr[] textures,uint width,uint height,ulong token){BindCount++;if(BindCount==1)FirstBind=token;if(BusyBind){BusyBind=false;return 2;}Target=token;Retiring=false;for(int i=0;i<3;i++)Ready[i]=false;return FailBind?-3:0;}
 internal void Produce(int count=1){for(int n=0;n<count;n++){SourceSequence++;if(Target==0||Retiring||Closed)continue;for(int k=0;k<3;k++){int i=(next+k)%3;if(Held[i])continue;Frames[i]=new NativeLiveTextureFrame{Sequence=SourceSequence,Generation=Generation,TargetGeneration=Target,Slot=(uint)i,Width=TargetWidth,Height=2,SourceWidth=1920,SourceHeight=1080,ClockId=Clock,DecodedTimestampUs=(long)SourceSequence*100,PresentationTimestampUs=-1,RowOrigin=0,ColorSpace=Color};Ready[i]=true;next=(i+1)%3;break;}}}
 public bool TryPoll(ulong after,out NativeLiveTextureFrame frame){frame=default;int pick=-1;for(int i=0;i<3;i++)if(Ready[i]&&!Held[i]&&Frames[i].Sequence>after&&(pick<0||Frames[i].Sequence>Frames[pick].Sequence))pick=i;if(pick<0)return false;frame=Frames[pick];Held[pick]=true;Ready[pick]=false;return true;}
 public int ReleaseSlot(uint slot,ulong token,ulong sequence){if(BusyRelease || AlwaysBusyRelease){BusyRelease=false;return 2;}if(!Held[slot]||Frames[slot].TargetGeneration!=token||Frames[slot].Sequence!=sequence)return -1;Held[slot]=false;ReleasedSequences.Add(sequence);return 0;}
 public int RetireTargets(){Retiring=true;for(int i=0;i<3;i++)Ready[i]=false;return 0;}
 public bool TargetsRetired=>Retiring&&!Held[0]&&!Held[1]&&!Held[2];
 public int Close(){CloseCount++;if(ThrowClose){ThrowClose=false;throw new System.Exception("interrupted close");}Closed=true;return 0;}public bool TryRelease(){if(!TargetsRetired||Callbacks>0)return false;Released=true;return true;}
 public void PumpRenderEvent(){Pumps++;if(DeferCallbacks)Callbacks++;if(!Idle)Produce();}internal void CompleteCallbacks(){Callbacks=0;}
}

 private readonly List<NativeLiveFrameConsumer> active = new List<NativeLiveFrameConsumer>();
 private readonly List<Fence> fences = new List<Fence>();
 private readonly List<string> warnings = new List<string>();
 private void CaptureWarning(string message, string stack, LogType type) {
  if (type == LogType.Warning && message.StartsWith("[HVLive]", StringComparison.Ordinal)) warnings.Add(message);
 }
 [SetUp] public void RequireGraphics() {
  if (SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null) Assert.Ignore("Realtime target ownership requires a graphics-enabled Editor.");
  warnings.Clear();
  Application.logMessageReceived += CaptureWarning;
 }
 [TearDown] public void Retire() {
  Application.logMessageReceived -= CaptureWarning;
  foreach (var fence in fences) { fence.Submit = null; fence.Complete = true; fence.Retry = false; }
  bool pending = false;
  try {
   foreach (var consumer in active) {
    consumer.Close();
    for (int i = 0; i < 4; i++) Step(consumer);
    pending |= consumer.Pending;
   }
  } finally { active.Clear(); fences.Clear(); }
  Assert.False(pending, "Every controlled consumer must retire without contaminating the next test.");
 }
 private Fence NewFence(bool complete=true){var fence=new Fence{Complete=complete};fences.Add(fence);return fence;}
 private NativeLiveFrameConsumer Consumer(Backend backend, Fence supplied = null, bool enabled = true,
     Func<(int frame, int rendered)> renderClock = null)
 {
  var fence = supplied ?? NewFence();
  if (supplied != null) fences.Add(fence);
  var consumer = new NativeLiveFrameConsumer(backend, 77, enabled, () => fence, renderClock);
  active.Add(consumer);
  return consumer;
 }

 private static void Step(NativeLiveFrameConsumer consumer)
 {
  consumer.Tick();
  consumer.SubmitSamplingFences();
 }
 private static void Check(bool value,string reason)=>Assert.That(value,Is.True,reason);

 // The ordinary event and a successful sampling event both drive RenderLive.
 // A refusal or a native Retry does not produce a new texture. A submitted
 // ticket is observed only on a later poll, never by advancing the test clock.
 [TestCase("normal", 470, null)]
 [TestCase("one-miss", 470, null)]
 [TestCase("no-tail", 313, "missedTail=[1-9]")]
 [TestCase("refused-tail", 313, "submitBusy=[1-9]")]
 [TestCase("retry-tail", 313, "retry=[1-9]")]
 [TestCase("metadata", 470, null)]
 [TestCase("low-render-rate", 156, "missedTail=[1-9]")]
 [TestCase("no-render", 0, "renderIdleMs=[1-9][0-9]{3,}")]
 [TestCase("never-accept", 0, "submitBusy=[1-9]")]
 [TestCase("always-retry", 0, "retry=[1-9]")]
 [TestCase("pending", 0, "pending=True pendingMs=[1-9]")]
 [TestCase("release-busy", 0, "releaseBusy=[1-9][0-9]* returning=[1-3]")]
 [TestCase("copy-held", 0, "copyHeld=3")]
 [TestCase("no-data", 0, "held=1")]
 public void RenderEventRecovery(string mode, int minimumUpdates, string diagnostic)
 {
  int tick = 0, rendered = 0;
  bool fault = false, atTail = false;
  var backend = new Backend();
  var fence = new Fence();
  var copy = NewFence(false);
  var consumer = Consumer(backend, fence, renderClock: () => (tick, rendered));
  consumer.SetLiveTimeout(5000000, () => tick * 40000L);
  fence.Submit = () => {
   if (fault && (mode == "never-accept" || atTail && mode == "refused-tail")) return false;
   fence.Retry = fault && (mode == "always-retry" || atTail && mode == "retry-tail");
   fence.Complete = !fault || mode != "pending";
   if (fence.Complete && !fence.Retry && !backend.Idle) backend.Produce();
   return true;
  };

  int updates = 0, peak = 0, maxAge = 0, resumesAt = -1;
  long previous = -1, atEnd = -1, ageSum = 0;
  for (; tick < 600; ++tick) {
   fault = tick >= 60 && tick < 550;
   backend.AlwaysBusyRelease = fault && mode == "release-busy";
   backend.Idle = fault && mode == "no-data";
   copy.Complete = !fault;
   backend.SourceSequence = (ulong)tick; // One source frame offered per 40 ms.
   atTail = false;
   consumer.Tick();
   long visible = -1;
   if (mode == "metadata") {
    if (consumer.TryGetLiveMetadata(out _, out _, out var sequence)) visible = (long)sequence;
   } else if (consumer.TryGetLatestFrame(-1, out var picture)) {
    visible = picture.FrameId;
    if (fault && mode == "copy-held" && visible != previous) {
     Assert.True(consumer.TryAcquireSourceCopyLease(in picture, out var lease));
     lease.RetireAfter(copy);
    }
   }
   if (mode == "pending" && tick == 184) Assert.False(backend.Closed);
   if (mode == "pending" && tick == 185) Assert.True(backend.Closed, "The original five-second deadline still applies.");
   if (tick >= 80 && tick < 550) {
    peak = Math.Max(peak, backend.HeldCount);
    if (visible > 0 && visible != previous) ++updates;
    if (minimumUpdates > 0) {
     Assert.Greater(visible, 0);
     int age = (int)(tick + 1 - visible) * 40;
     maxAge = Math.Max(maxAge, age);
     ageSum += age;
    }
   }
   if (visible > 0) previous = visible;
   if (tick >= 550 && visible > atEnd && resumesAt < 0) resumesAt = tick;
   if (!fault || mode != "no-render" && (mode != "low-render-rate" || tick % 3 == 0)) {
    atTail = true;
    if (!fault || mode != "no-tail" && mode != "metadata" && mode != "low-render-rate" &&
        (mode != "one-miss" || tick != 60)) consumer.SubmitSamplingFences();
    ++rendered;
   }
   if (tick != 549) continue;
   atEnd = previous;
   int armsBeforeReport = fence.Arms, pumpsBeforeReport = backend.Pumps;
   string report = consumer.GetLiveDiagnostics();
   StringAssert.IsMatch("polls=[1-9][0-9]* published=[1-9][0-9]*", report);
   if (mode == "no-data") StringAssert.Contains("wait=poll",report);
   if (mode == "release-busy") StringAssert.Contains("wait=return",report);
   if (mode == "copy-held") StringAssert.Contains("wait=copy",report);
   if (mode == "pending") StringAssert.Contains("wait=completion",report);
   if (mode == "no-render") StringAssert.Contains("wait=render",report);
   if (mode == "never-accept") StringAssert.Contains("wait=submit",report);
   if (mode == "always-retry") StringAssert.Contains("wait=retry",report);
   StringAssert.Contains("[HVLive] source=77 generation=1 target=1 last=" + atEnd + " ", report);
   if (diagnostic != null) StringAssert.IsMatch(diagnostic, report);
   bool sustained = mode == "no-tail" || mode == "refused-tail" || mode == "retry-tail";
   StringAssert.IsMatch(sustained ? "sparePumps=[1-9]" : "sparePumps=0 ", report);
   Assert.AreEqual(armsBeforeReport, fence.Arms);
   Assert.AreEqual(pumpsBeforeReport, backend.Pumps);
   TestContext.WriteLine($"{mode} updates={updates} peakHeld={peak} endHeld={backend.HeldCount} last={atEnd}");
   if (minimumUpdates > 0) {
    TestContext.WriteLine($"Mean/max age (ms) = {ageSum / 470.0:F1}/{maxAge}");
    Assert.GreaterOrEqual(updates, minimumUpdates);
    Assert.GreaterOrEqual(visible, 546);
    Assert.LessOrEqual(maxAge, mode == "low-render-rate" ? 120 : mode == "normal" ? 40 : 80);
    Assert.IsEmpty(consumer.LastError);
    if (mode == "normal" || mode == "metadata") Assert.LessOrEqual(peak, 2);
    if (mode == "metadata") Assert.Zero(fence.Arms);
   } else {
    Assert.Zero(updates);
    Assert.AreEqual(-1, visible);
    Assert.GreaterOrEqual(backend.HeldCount, mode == "no-data" ? 1 : 2);
    StringAssert.Contains(mode == "pending" ? "no completion proof after 5s" : "Live preview stopped advancing.", consumer.LastError);
   }
  }
  if (diagnostic == null) Assert.IsEmpty(warnings);
  else {
   Assert.That(warnings.Count, Is.InRange(1, 2), "Warnings must be rate limited across the 19.6 second fault.");
   StringAssert.Contains("source=77 generation=1 target=1 last=", warnings[0]);
   StringAssert.IsMatch(diagnostic, warnings[0]);
   StringAssert.DoesNotContain("rtsp://", warnings[0]);
   if (minimumUpdates > 0) StringAssert.IsMatch("recovered=[1-9]", warnings[0]);
  }
  if (mode == "pending") {
   Assert.True(consumer.Pending);
   Assert.False(backend.Released);
  } else {
   Assert.That(resumesAt, Is.InRange(550, 553));
   Assert.GreaterOrEqual(previous, 597);
   Assert.IsEmpty(consumer.LastError);
  }
 }

 // 25 Hz source with an independent player clock. The producer can use only
 // targets free at submission time. Poll cannot retroactively copy a frame.
 [TestCase(30,400)]
 [TestCase(40,500)]
 [TestCase(60,500)]
 public void MissingTailWithIndependent25HzSource(int renderHz, int expected)
 {
  int tick = 0, updates = 0;
  long last = -1;
  var backend = new Backend();
  var fence = new Fence();
  var consumer = Consumer(backend, fence, renderClock: () => (tick,tick));
  consumer.SetLiveTimeout(5000000, () => tick * 1000000L / renderHz);
  fence.Submit = () => { backend.Produce(); return true; };
  for (; tick < 24 * renderHz; ++tick) {
   long offered = 1 + tick * 25L / renderHz;
   backend.SourceSequence = (ulong)(offered - 1);
   consumer.Tick();
   if (consumer.TryGetLatestFrame(last, out var picture)) {
    Assert.That(picture.FrameId, Is.InRange(last + 1,offered));
    last = picture.FrameId;
    if (tick >= 4 * renderHz) ++updates;
   }
   if (tick < renderHz) consumer.SubmitSamplingFences();
  }
  Assert.That(updates, Is.InRange(expected,500));
  Assert.IsEmpty(consumer.LastError);
 }

 [Test] public void OnlyAConfirmedFallbackCanFillTheSpareSlotWhileTheNextBorrowWaits()
 {
  int frame = 0;
  var backend = new Backend();
  var fence = new Fence();
  var consumer = Consumer(backend, fence, renderClock: () => (frame, frame));
  fence.Submit = () => { backend.Produce(); return true; };
  consumer.Tick();
  ++frame; consumer.Tick();
  Assert.True(consumer.TryGetLatestFrame(-1, out var first));
  ++frame; consumer.Tick();
  Assert.True(consumer.TryGetLatestFrame(first.FrameId, out var second));
  Assert.AreEqual(2, backend.Pumps, "An ordinary frame still reserves its callback for the tail.");
  ++frame; consumer.Tick();
  Assert.AreEqual(1, fence.Arms);
  Assert.False(backend.ReleasedSequences.Contains((ulong)first.FrameId));
  ++frame; consumer.Tick();
  Assert.True(consumer.TryGetLatestFrame(second.FrameId, out var next));
  Assert.True(backend.ReleasedSequences.Contains((ulong)first.FrameId));
  Assert.AreEqual(2, backend.Pumps, "A single missed tail should not compete with the next tail.");
  ++frame; consumer.Tick();
  ++frame; consumer.Tick();
  Assert.True(consumer.TryGetLatestFrame(next.FrameId, out var third));
  Assert.AreEqual(3, backend.Pumps, "Only a spare target may be filled while waiting for the next render.");
  Assert.AreEqual(2, fence.Arms, "The new borrow still needs a render before retry.");
  ++frame; fence.Complete = false; consumer.Tick();
  Assert.True(consumer.TryGetLatestFrame(third.FrameId, out var fourth));
  Assert.AreNotSame(next.Texture, fourth.Texture);
  Assert.AreNotSame(third.Texture, fourth.Texture);
  Assert.AreEqual(3, backend.HeldCount);
  for (int i=0; i<4; i++) { ++frame; consumer.Tick(); }
  Assert.AreEqual(3, fence.Arms, "No resubmission or release without proof.");
  Assert.AreEqual(3, backend.HeldCount);
  Assert.True(consumer.TryGetMatchedFrame(next.FrameId,77,1,out _));
  fence.Complete = true;
  ++frame; consumer.Tick();
  Assert.False(backend.ReleasedSequences.Contains((ulong)next.FrameId), "The late proof cannot retire a new borrow.");
 }

 [Test] public void MultiFrameCompletionsDoNotIncreaseQueuePressure()
 {
  int frame = 0;
  var backend = new Backend();
  var fence = new Fence();
  var consumer = Consumer(backend, fence, renderClock: () => (frame,frame));
  // Model a copy and its sampling proof becoming visible two renders later.
  int due = -1;
  fence.Submit = () => { due = frame + 2; fence.Complete = false; return true; };
  for (; frame < 64; ++frame) {
   if (frame == due) { fence.Complete = true; backend.Idle = false; backend.Produce(); }
   else backend.Idle = frame > 1;
   consumer.Tick();
   Assert.LessOrEqual(backend.HeldCount,2);
   if (frame > 0) Assert.NotNull(consumer.CurrentTexture);
  }
  Assert.Greater(fence.Arms,10, "Delayed completion must still make progress.");
  StringAssert.Contains("sparePumps=0 ",consumer.GetLiveDiagnostics());
 }

 [Test] public void BusyOrRetryIsBoundedByFrameAndRenderEvenDuringClose()
 {
  int frame = 1, render = 1;
  var fence = new Fence { Submit = () => false };
  var backend = new Backend();
  var consumer = Consumer(backend, fence, renderClock: () => (frame, render));
  consumer.Tick(); consumer.Tick();
  Assert.NotNull(consumer.CurrentTexture);
  consumer.Tick();
  ++frame;
  consumer.Tick();
  Assert.Zero(fence.Arms, "A main-loop tick without a render is not an opportunity.");
  ++render;
  for (int i = 0; i < 5; ++i) consumer.Tick();
  Assert.AreEqual(1, fence.Arms);
  ++frame;
  consumer.Tick();
  Assert.AreEqual(1, fence.Arms, "Busy must consume this render opportunity.");
  fence.Submit = null; fence.Retry = true;
  ++render;
  for (int i = 0; i < 5; ++i) consumer.Tick();
  Assert.AreEqual(2, fence.Arms);
  consumer.Close();
  ++render;
  consumer.Tick();
  Assert.AreEqual(2, fence.Arms, "An extra render within the same frame is insufficient.");
  Assert.False(backend.Released);
  fence.Retry = false; fence.Complete = false;
  ++frame;
  consumer.Tick();
  Assert.AreEqual(3, fence.Arms);
  ++frame; ++render;
  consumer.Tick();
  Assert.AreEqual(3, fence.Arms, "Only one notification may be outstanding.");
  Assert.True(consumer.Pending);
  fence.Complete = true;
  consumer.Tick();
  Assert.True(backend.Released);
 }

 [Test] public void ReborrowBeforeRetryAndOutstandingCopyBlockRebind()
 {
  int frame = 0;
  var backend = new Backend();
  var fence = new Fence();
  var consumer = Consumer(backend, fence, renderClock: () => (frame, frame));
  consumer.Tick(); consumer.Tick();
  Assert.True(consumer.TryGetLatestFrame(-1, out var old));
  Assert.True(consumer.TryAcquireSourceCopyLease(in old, out var lease));
  var copy = NewFence(false);
  lease.RetireAfter(copy);
  consumer.Tick();
  ++frame;
  Assert.True(consumer.TryGetMatchedFrame(old.FrameId, 77, 1, out _));
  consumer.Tick();
  Assert.Zero(fence.Arms, "A new borrow needs its own render boundary.");
  backend.NoGeometry = true;
  ++frame;
  consumer.Tick();
  Assert.AreEqual(1, fence.Arms);
  backend.Generation = 2; backend.NoGeometry = false;
  consumer.Tick();
  Assert.IsNull(consumer.CurrentTexture);
  Assert.False(backend.ReleasedSequences.Contains(1UL));
  Assert.AreEqual(1, backend.BindCount);
  copy.Complete = true;
  for (int i = 0; i < 4; ++i) { ++frame; consumer.Tick(); }
  Assert.True(lease.IsRetired);
  Assert.AreEqual(2, backend.BindCount);
  Assert.True(consumer.TryGetLatestFrame(-1, out var current));
  Assert.AreEqual(2UL, current.Generation);
  Assert.False(consumer.TryGetMatchedFrame(old.FrameId, 77, 1, out _));
  Assert.False(consumer.TryGetMatchedFrame(current.FrameId, 78, 2, out _));
  Assert.False(consumer.TryAcquireSourceCopyLease(in old, out _));
  Assert.AreEqual(1, fence.Arms);
 }
 [TestCase(0)][TestCase(1)][TestCase(2)][TestCase(3)]
 public void PhotoBeforeOldSlotReused(int lag) {
  var b=new Backend();var c=Consumer(b);Step(c);Step(c);
  c.UpdateMatchWindow(true,0,1);
  for(int i=0;i<lag;i++)Step(c);
  for(int player=0;player<4;player++){
   Assert.True(c.TryGetMatchedFrame(1,77,1,out var same));
   Assert.AreEqual(1,same.FrameId);Assert.False(c.TryGetMatchedFrame(1,77,2,out _));
  }
  c.UpdateMatchWindow(false,0,1);
  for(int i=0;i<4;i++)Step(c);
  Assert.That(b.ReleasedSequences,Does.Contain(1UL));
  Assert.False(c.TryGetMatchedFrame(1,77,1,out _));
 }
 [Test] public void LiveStallsWhileAnalysisAdvances() {
  var b=new Backend();long now=10;var c=Consumer(b);c.SetLiveTimeout(100,()=>now);
  Step(c);Step(c);b.Idle=true;Step(c);
  now=109;Assert.True(c.TryGetLatestFrame(-1,out var old));
  now=110;Assert.False(c.TryGetLatestFrame(-1,out _));
  Assert.False(c.TryGetMatchedFrame(old.FrameId,77,1,out _));Assert.IsNull(c.CurrentTexture);
  Assert.AreEqual(InputSourceState.Streaming,c.State);
  b.Produce();Step(c);Assert.True(c.TryGetLatestFrame(old.FrameId,out _));
 }
 [Test] public void BrokenSamplingSignalNeverProvesCompletion() {
  Assert.AreEqual(LiveSamplingResult.Pending,NativeLiveFrameConsumer.SignalResult(-1,11,0));
  Assert.AreEqual(LiveSamplingResult.Retry,NativeLiveFrameConsumer.SignalResult(8,0,1));
  Assert.AreEqual(LiveSamplingResult.Complete,NativeLiveFrameConsumer.SignalResult(8,0,2));
  Assert.Throws<System.InvalidOperationException>(()=>NativeLiveFrameConsumer.SignalResult(-1,9,2));
  Assert.Throws<System.InvalidOperationException>(()=>NativeLiveFrameConsumer.SignalResult(4,0,2));
  Assert.Throws<System.InvalidOperationException>(()=>NativeLiveFrameConsumer.SignalResult(8,0,3));
 }
 [Test] public void ReconnectedBeforeQueueDoesNotShowPreviousGeneration() {
  var b=new Backend();var c=Consumer(b);Step(c);Step(c);
  Assert.True(c.TryGetLatestFrame(-1,out var old));
  b.NoGeometry=true; b.Generation=2;Step(c);
  Assert.False(c.TryGetLatestFrame(-1,out _));Assert.False(c.TryGetMatchedFrame(old.FrameId,77,1,out _));
  b.NoGeometry=false; for(int i=0;i<6;i++)Step(c);
  Assert.True(c.TryGetLatestFrame(-1,out var next));Assert.AreEqual(2UL,next.Generation);
 }
 [Test] public void BusyReleaseDoesNotForgetLeaseAndCanRetry() {
  var b=new Backend();var c=Consumer(b);Step(c);Step(c);b.BusyRelease=true;
  Step(c);Step(c);Step(c);
  Assert.That(b.ReleasedSequences,Does.Contain(1UL));Assert.IsFalse(b.Closed);
  Assert.IsTrue(c.TryGetLatestFrame(-1,out _));
 }
 [Test] public void BusyBindReusesTargetsWhileGeometryIsStable() {
  var b=new Backend{BusyBind=true};var c=Consumer(b);
  for(int i=0;i<5;i++)Step(c);
  Assert.That(b.BindCount,Is.EqualTo(2));
  Assert.That(b.Target,Is.EqualTo(b.FirstBind),"Do not allocate and clear three more textures for a temporary device lock");
  Assert.True(c.TryGetLatestFrame(-1,out _));
 }
 [Test] public void GeometryChangesDuringBindRetiresAndRetries() {
  var b=new Backend{BusyBind=true};var c=Consumer(b);
  Step(c);b.Generation=2;b.TargetWidth=4;
  for(int i=0;i<6;i++)Step(c);
  Assert.That(b.BindCount,Is.EqualTo(2));Assert.True(c.TryGetLatestFrame(-1,out var frame));
  Assert.AreEqual(2UL,frame.Generation);Assert.AreEqual(4,frame.Texture.width);
  Assert.AreNotEqual(b.Target,b.FirstBind);
 }
 [Test] public void CloseExceptionKeepsAProgressOwner() {
  var b=new Backend{ThrowClose=true};var c=Consumer(b);Step(c);Step(c);
  Assert.DoesNotThrow(()=>c.Close());for(int i=0;i<5;i++)Step(c);
  Assert.That(b.CloseCount,Is.EqualTo(2));Assert.That(c.Pending,Is.False);
 }
 [Test] public void MetadataDoesNotBorrowAcrossPublicationResizeAndClose()
 {
  var backend = new Backend();
  var fence = new Fence();
  var consumer = Consumer(backend, fence);
  Step(consumer);
  Assert.False(consumer.TryGetLiveMetadata(out _, out _, out _));
  Step(consumer);
  for (int i = 0; i < 4; ++i) {
   Assert.True(consumer.TryGetLiveMetadata(out int width, out int height, out ulong sequence));
   Assert.AreEqual(2, width); Assert.AreEqual(2, height); Assert.AreEqual(1UL, sequence);
  }
  Step(consumer);
  Assert.That(backend.ReleasedSequences, Does.Contain(1UL));
  Assert.That(fence.Arms, Is.Zero);
  backend.Generation++;
  backend.TargetWidth = 4;
  Step(consumer);
  Assert.False(consumer.TryGetLiveMetadata(out _, out _, out _));
  for (int i = 0; i < 5; ++i) Step(consumer);
  Assert.True(consumer.TryGetLiveMetadata(out int resized, out _, out ulong next));
  Assert.AreEqual(4, resized); Assert.That(next, Is.GreaterThan(1UL));
  Assert.That(fence.Arms, Is.Zero);
  consumer.Close();
  Assert.False(consumer.TryGetLiveMetadata(out int w, out int h, out ulong seq));
  Assert.AreEqual(0, w); Assert.AreEqual(0, h); Assert.AreEqual(0UL, seq);
 }
 [Test] public void UnexposedColdStartDoesNotSubmitASamplingFence()
 {
  var backend = new Backend();
  var sampling = new Fence();
  var consumer = Consumer(backend, sampling);
  for (int i = 0; i < 6; i++) consumer.Tick();
  Assert.That(backend.ReleasedSequences.Contains(1UL), Is.True);
  Assert.That(sampling.Arms, Is.Zero);
 }

 [Test] public void BorrowedSlotWaitsAcrossPollingAndExitWithoutARenderSubmission()
 {
  var backend = new Backend();
  var sampling = new Fence();
  var consumer = Consumer(backend, sampling);
  consumer.Tick();
  consumer.Tick();
  Assert.That(consumer.CurrentTexture, Is.Not.Null);
  consumer.Tick();
  for (int i = 0; i < 4; i++) consumer.Tick();
  Assert.That(backend.ReleasedSequences.Contains(1UL), Is.False);
  consumer.Close();
  for (int i = 0; i < 4; i++) consumer.Tick();
  Assert.That(sampling.Arms, Is.Zero);
  Assert.That(consumer.Pending, Is.True);
  Assert.That(backend.ReleasedSequences.Contains(1UL), Is.False);
  consumer.SubmitSamplingFences();
  consumer.Tick();
  Assert.That(backend.ReleasedSequences.Contains(1UL), Is.True);
  Assert.That(consumer.Pending, Is.False);
 }

 [Test] public void NoRecordingAndAnOldTargetProofCannotReleaseAReboundSlot()
 {
  var backend = new Backend();
  var fence = new Fence { Complete = false, Retry = true };
  var consumer = Consumer(backend, fence);
  consumer.Tick();
  consumer.Tick();
  Assert.That(consumer.CurrentTexture, Is.Not.Null);
  backend.Generation = 2;
  Step(consumer);
  ulong originalTarget = backend.Target;
  consumer.Tick(); // The native callback rejected a missing Vulkan command buffer.
  Assert.That(backend.Target, Is.EqualTo(originalTarget));
  Assert.That(backend.ReleasedSequences, Is.Empty);

  fence.Retry = false;
  consumer.SubmitSamplingFences();
  fence.Complete = true;
  consumer.Tick();
  consumer.Tick();
  Assert.That(backend.Target, Is.GreaterThan(originalTarget));
  Assert.That(consumer.TryGetLatestFrame(-1, out var replacement), Is.True);
  consumer.Close();
  consumer.Tick();
  Assert.That(backend.ReleasedSequences.Contains((ulong)replacement.FrameId), Is.False);
  Assert.That(consumer.Pending, Is.True);
 }

 [Test] public void ReadyReborrowDiscardsInFlightProofEvenWhenRetirementClearsProtection()
 {
  var backend = new Backend();
  var fence = new Fence { Complete = false };
  var consumer = Consumer(backend, fence);
  consumer.Tick();
  consumer.Tick();
  Assert.That(consumer.TryGetLatestFrame(-1, out var old), Is.True);
  consumer.Tick();
  consumer.SubmitSamplingFences();
  Assert.That(fence.Arms, Is.EqualTo(1));
  Assert.That(consumer.TryGetMatchedFrame(old.FrameId, old.SourceId, old.Generation, out var photo), Is.True);
  Assert.That(consumer.ProtectMatchedFrame(in photo), Is.True);
  consumer.Close();
  fence.Complete = true;
  consumer.Tick();
  Assert.That(backend.ReleasedSequences.Contains((ulong)old.FrameId), Is.False);
  fence.Complete = false;
  consumer.SubmitSamplingFences();
  Assert.That(fence.Arms, Is.EqualTo(2));
  consumer.Tick();
  Assert.That(consumer.Pending, Is.True);
  fence.Complete = true;
  consumer.Tick();
  Assert.That(backend.ReleasedSequences.Contains((ulong)old.FrameId), Is.True);
  Assert.That(consumer.Pending, Is.False);
 }

 [Test] public void TargetEncodingWorksWithDefaultUnitySampling()
 {
  var consumer=Consumer(new Backend());consumer.Tick();consumer.Tick();
  Assert.That(consumer.TryGetLatestFrame(-1,out var frame),Is.True);
  var texture=(RenderTexture)frame.Texture;
  Assert.That(texture.graphicsFormat,Is.EqualTo(QualitySettings.activeColorSpace==ColorSpace.Linear?GraphicsFormat.R8G8B8A8_SRGB:GraphicsFormat.R8G8B8A8_UNorm));
  Assert.That(frame.RowOrigin,Is.EqualTo(FrameRowOrigin.UnityBottomLeft));
  Assert.That(frame.ColorSpace,Is.EqualTo(FrameColorSpace.Srgb));
 }

 [Test] public void LiveAdvancesWithoutAnAnalysisClaimOrResult()
 {
  var b=new Backend();var c=Consumer(b);c.Tick();c.Tick();Check(c.TryGetLatestFrame(-1,out var first),"first live missing");for(int i=0;i<12;i++)c.Tick();Check(c.TryGetLatestFrame(first.FrameId,out var next),"independent live stopped");Check(next.SourceId==77&&next.Generation==1&&next.FrameId>first.FrameId,"source identity changed");c.Close();c.Tick();
 }

 [Test] public void SlowConsumerSelectsNewestSourceFrameWithoutReplay()
 {
  var b=new Backend();var c=Consumer(b);c.Tick();c.Tick();c.TryGetLatestFrame(-1,out var first);b.Produce(60);ulong newest=b.SourceSequence;c.Tick();Check(c.TryGetLatestFrame(-1,out var frame)&&frame.FrameId==(long)newest,"did not pick latest");Check(frame.FrameId-first.FrameId>=60,"replayed old history");c.Close();c.Tick();
 }

 [Test] public void HeldMatchedTargetRemainsImmutableWhileLiveAdvances()
 {
  var b=new Backend();var c=Consumer(b);c.Tick();c.Tick();c.TryGetLatestFrame(-1,out var first);Check(c.ProtectMatchedFrame(in first),"cannot pin matched");int held=Array.FindIndex(b.Frames,x=>x.Sequence==(ulong)first.FrameId);for(int i=0;i<15;i++)c.Tick();Check(b.Held[held]&&b.Frames[held].Sequence==(ulong)first.FrameId,"held texture overwritten");Check(c.TryGetLatestFrame(first.FrameId,out var latest)&&latest.Texture!=first.Texture,"live stopped behind matched reader");c.Close();c.Tick();
 }

 [Test] public void CopyAndSamplingFencesDelayTargetReleaseAndClose()
 {
  var backend = new Backend();
  var sampling = new Fence { Complete = false };
  var consumer = Consumer(backend, sampling);
  consumer.Tick();
  consumer.Tick();
  Assert.That(consumer.TryGetLatestFrame(-1, out var first), Is.True);
  Assert.That(consumer.TryAcquireSourceCopyLease(in first, out var lease), Is.True);
  var copy = NewFence(false);
  lease.RetireAfter(copy);
  consumer.Close();
  Step(consumer);
  copy.Complete = true;
  consumer.Tick();
  Assert.That(consumer.Pending, Is.True);
  Assert.That(backend.Released, Is.False);
  sampling.Complete = true;
  consumer.Tick();
  Assert.That(consumer.Pending, Is.False);
  Assert.That(backend.Released, Is.True);
 }

 [Test] public void ClearingMatchedProtectionWaitsForSamplingAndQueuedCopyBeforeReturningSlot()
 {
  var backend=new Backend();var sampling=new Fence();
  var consumer=Consumer(backend,sampling);consumer.Tick();consumer.Tick();
  Assert.That(consumer.TryGetLatestFrame(-1,out var photo),Is.True);
  Assert.That(consumer.ProtectMatchedFrame(in photo),Is.True);
  Assert.That(consumer.TryAcquireSourceCopyLease(in photo,out var copy),Is.True);
  var copyFence=NewFence(false);copy.RetireAfter(copyFence);
  for(int i=0;i<6;i++)consumer.Tick();
  sampling.Complete=false;consumer.ReleaseMatchedFrame(in photo);
  for(int i=0;i<3;i++)Step(consumer);
  Assert.That(sampling.Arms,Is.GreaterThan(0),"Cleared presentation must re-arm GPU sampling retirement.");
  Assert.That(backend.ReleasedSequences.Contains((ulong)photo.FrameId),Is.False);
  sampling.Complete=true;consumer.Tick();
  Assert.That(backend.ReleasedSequences.Contains((ulong)photo.FrameId),Is.False,"A queued copy still owns the pixels.");
  copyFence.Complete=true;consumer.Tick();
  Assert.That(backend.ReleasedSequences.Contains((ulong)photo.FrameId),Is.True,"Finished photo retention must return its live target without restarting input.");
  Assert.That(consumer.TryGetLatestFrame(photo.FrameId,out _),Is.True);
 }

 [Test] public void ClearingAnOldPhotoCannotUnprotectItsReplacementOrANewGeneration()
 {
  var backend=new Backend();var consumer=Consumer(backend);consumer.Tick();consumer.Tick();
  consumer.TryGetLatestFrame(-1,out var old);Assert.That(consumer.ProtectMatchedFrame(in old),Is.True);
  for(int i=0;i<3;i++)consumer.Tick();consumer.TryGetLatestFrame(-1,out var replacement);
  Assert.That(consumer.ProtectMatchedFrame(in replacement),Is.True);
  consumer.ReleaseMatchedFrame(in old);for(int i=0;i<6;i++)consumer.Tick();
  Assert.That(backend.ReleasedSequences.Contains((ulong)replacement.FrameId),Is.False);
  backend.Generation=2;for(int i=0;i<5;i++)Step(consumer);
  Assert.That(consumer.TryGetLatestFrame(-1,out var nextGeneration),Is.True);
  Assert.That(consumer.ProtectMatchedFrame(in nextGeneration),Is.True);
  consumer.ReleaseMatchedFrame(in replacement);for(int i=0;i<6;i++)consumer.Tick();
  Assert.That(backend.ReleasedSequences.Contains((ulong)nextGeneration.FrameId),Is.False);
 }

 [Test] public void PreviewDisabledDoesNotStopSourceOrAllocateTargets()
 {
  var b=new Backend();var c=Consumer(b,null,false);for(int i=0;i<10;i++){b.Produce();c.Tick();}Check(c.State==InputSourceState.Streaming&&c.CurrentTexture==null&&b.BindCount==0&&b.CloseCount==0,"preview disabled source");c.Close();c.Tick();
 }

 [Test] public void ReconnectIdentityAdvancesBeforeInference()
 {
  var b=new Backend();var c=Consumer(b);c.Tick();c.Tick();c.TryGetLatestFrame(-1,out var old);b.Generation=3;for(int i=0;i<5;i++)Step(c);Check(c.TryGetLatestFrame(-1,out var frame)&&frame.Generation==3&&frame.SourceId==old.SourceId,"decoder generation not followed");Check(!c.TryGetMatchedFrame(old.FrameId,old.SourceId,old.Generation,out _),"old binding revived");c.Close();c.Tick();
 }

 [Test] public void PreviewFailureDoesNotStopHealthyAnalysisSource()
 {
  var b=new Backend{FailBind=true};var c=Consumer(b);c.Tick();c.Tick();Check(c.State==InputSourceState.Streaming&&c.CurrentTexture==null&&c.LastError.Length>0,"preview failure stopped source or hid reason");c.Close();c.Tick();
 }
 [Test] public void RejectedCompletedMetadataStillRetiresItsActualLease()
 {
  var backend=new Backend{Clock=0};var consumer=Consumer(backend);consumer.Tick();consumer.Tick();
  for(int i=0;i<4;i++)consumer.Tick();
  Assert.That(consumer.State,Is.EqualTo(InputSourceState.Streaming));Assert.That(consumer.LastError,Is.Not.Empty);
  Assert.That(consumer.Pending,Is.False,"Invalid completed metadata must not leak its proven target lease.");
 }
 [Test] public void UnknownSourceEncodingRemainsUnknownMetadata()
 {
  var consumer=Consumer(new Backend{Color=0});consumer.Tick();consumer.Tick();Assert.That(consumer.TryGetLatestFrame(-1,out var frame),Is.True);
  Assert.That(frame.ColorSpace,Is.EqualTo(FrameColorSpace.Unknown));
 }
 [Test] public void RetiredTargetsDoNotEnqueueCallbacksThatStarveFinalRelease()
 {
  var backend=new Backend{DeferCallbacks=true};var consumer=Consumer(backend);consumer.Tick();backend.CompleteCallbacks();consumer.Tick();backend.CompleteCallbacks();
  consumer.Close();for(int i=0;i<5;i++){consumer.Tick();backend.CompleteCallbacks();}
  Assert.That(consumer.Pending,Is.False);Assert.That(backend.Released,Is.True);
 }
}
}
