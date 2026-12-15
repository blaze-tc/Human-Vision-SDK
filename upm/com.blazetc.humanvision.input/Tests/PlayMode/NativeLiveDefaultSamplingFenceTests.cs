using System;
using System.Collections;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.TestTools;
using UnityEngine.UI;
namespace HumanVision.Input.Tests
{
    // The PlayerLoop test renders a real borrowed Texture using RawImage.
    // The test fence reports completion after a synchronous GPU readback so
    // batch playback does not depend on whether the editor presents its window.
    public sealed class NativeLiveDefaultSamplingFenceTests
    {
        private sealed class Backend : INativeLiveConsumerApi
        {
            internal ulong Target, Sequence; internal bool Retiring, Released;
            private readonly bool[] held = new bool[3];
            internal int HeldCount { get { int count=0;foreach(bool value in held)if(value)++count;return count; } }
            public InputSourceState State => InputSourceState.Streaming;
            public string LastError => "";
            public bool TryGetGeometry(out NativeLiveGeometry value) { value=new NativeLiveGeometry {Generation=1,Width=2,Height=2,SourceWidth=2,SourceHeight=2};return true; }
            public int BindTargets(IntPtr[] targets,uint width,uint height,ulong generation) {Target=generation;return 0;}
            public bool TryPoll(ulong after,out NativeLiveTextureFrame value) {
                value=default;if(Retiring)return false;
                for(uint i=0;i<3;i++)if(!held[i]){held[i]=true;value=new NativeLiveTextureFrame {Sequence=++Sequence,Generation=1,TargetGeneration=Target,Slot=i,Width=2,Height=2,SourceWidth=2,SourceHeight=2,ClockId=42,DecodedTimestampUs=(long)Sequence*100};return true;}
                return false;
            }
            public int ReleaseSlot(uint slot,ulong generation,ulong sequence){if(!held[slot]||generation!=Target)return -1;held[slot]=false;return 0;}
            public int RetireTargets(){Retiring=true;return 0;}
            public bool TargetsRetired => Retiring && HeldCount==0;
            public int Close(){return 0;}
            public bool TryRelease(){Released=TargetsRetired;return Released;}
            public void PumpRenderEvent(){}
        }
        private sealed class RenderProof : ILiveSamplingFence
        {
            internal int Submissions;
            internal bool Complete;
            public bool TrySubmit() { ++Submissions; Complete = false; return true; }
            public LiveSamplingResult Poll() => Complete ? LiveSamplingResult.Complete : LiveSamplingResult.Pending;
            public void Dispose() { }
        }

        private Backend backend;
        private RenderProof proof;
        private NativeLiveFrameConsumer consumer;
        private GameObject graphicsCamera, canvasOwner;
        private RenderTexture graphicsTarget;
        private Texture2D pixel;
        private RawImage rawImage;
        private Camera camera;

        [SetUp] public void CreateRenderedContext()
        {
            Assert.That(Application.isPlaying, Is.True);
            Assert.That(SystemInfo.graphicsDeviceType, Is.Not.EqualTo(GraphicsDeviceType.Null));
            graphicsTarget = new RenderTexture(16, 16, 0);
            pixel = new Texture2D(1, 1, TextureFormat.RGBA32, false);
            graphicsCamera = new GameObject("live fence test camera", typeof(Camera));
            camera = graphicsCamera.GetComponent<Camera>();
            camera.enabled = false;
            camera.targetTexture = graphicsTarget;
            camera.orthographic = true;
            camera.orthographicSize = 1;
            camera.transform.position = new Vector3(0, 0, -5);
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = Color.black;
            camera.cullingMask = 1 << 15;
            canvasOwner = new GameObject("live preview", typeof(RectTransform), typeof(Canvas)) { layer = 15 };
            var canvas = canvasOwner.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.WorldSpace;
            canvas.worldCamera = camera;
            ((RectTransform)canvas.transform).sizeDelta = Vector2.one;
            var image = new GameObject("existing preview RawImage", typeof(RectTransform), typeof(RawImage)) { layer = 15 };
            image.transform.SetParent(canvas.transform, false);
            rawImage = image.GetComponent<RawImage>();
            rawImage.rectTransform.anchorMax = Vector2.one;
            rawImage.rectTransform.offsetMin = rawImage.rectTransform.offsetMax = Vector2.zero;
            backend = new Backend();
            proof = new RenderProof();
            consumer = new NativeLiveFrameConsumer(backend, 77, true, () => proof,
                () => (Time.frameCount, Time.renderedFrameCount));
        }

        [UnityTearDown] public IEnumerator RetireRenderedContext()
        {
            if (rawImage != null) rawImage.texture = null;
            if (consumer != null)
            {
                consumer.Close();
                for (int i = 0; i < 3 && consumer.Pending; ++i)
                {
                    consumer.SubmitSamplingFences();
                    RenderPixel();
                    proof.Complete = true;
                    consumer.Tick();
                }
                Assert.That(consumer.Pending, Is.False);
            }
            UnityEngine.Object.Destroy(canvasOwner);
            UnityEngine.Object.Destroy(graphicsCamera);
            UnityEngine.Object.Destroy(graphicsTarget);
            UnityEngine.Object.Destroy(pixel);
            yield return null;
        }

        [UnityTest] public IEnumerator RawImageRebindWaitsForRenderedSamplingCompletion()
        {
            consumer.Tick();
            var old = (RenderTexture)consumer.CurrentTexture;
            Paint(old, Color.red);
            rawImage.texture = old;
            yield return null;
            consumer.Tick();
            var next = (RenderTexture)consumer.CurrentTexture;
            Assert.That(next, Is.Not.SameAs(old));
            Assert.That(RenderPixel().r, Is.GreaterThan(0.8f), "The old slot is still sampled until the RawImage rebinds.");
            Assert.That(backend.HeldCount, Is.EqualTo(2));
            Assert.That(proof.Submissions, Is.Zero);

            Paint(next, Color.green);
            rawImage.texture = next;
            Assert.That(RenderPixel().g, Is.GreaterThan(0.8f));
            consumer.SubmitSamplingFences();
            consumer.Tick();
            Assert.That(proof.Submissions, Is.EqualTo(1));
            Assert.That(backend.HeldCount, Is.EqualTo(3), "An issued sampling fence is not completion.");
            proof.Complete = true;
            consumer.Close();
            consumer.Tick();
            Assert.That(backend.HeldCount, Is.EqualTo(1), "Only the previously sampled slot with matching proof may return.");
            rawImage.texture = null;
            consumer.SubmitSamplingFences();
            RenderPixel();
            proof.Complete = true;
            consumer.Tick();
            Assert.That(backend.Released, Is.True);
        }

        [UnityTest] public IEnumerator MissedTailNeedsAnotherRenderAndMatchingCompletion()
        {
            consumer.Tick();
            var old = (RenderTexture)consumer.CurrentTexture;
            Paint(old, Color.red);
            rawImage.texture = old;
            yield return null;
            Assert.Greater(RenderPixel().r, 0.8f);

            consumer.Tick();
            var next = (RenderTexture)consumer.CurrentTexture;
            Assert.AreNotSame(old, next);
            Paint(next, Color.green);
            rawImage.texture = next;
            consumer.Tick();
            Assert.Zero(proof.Submissions, "Repeated ticks cannot stand in for rendering.");
            int rendered = Time.renderedFrameCount;
            yield return null;
            Assert.Greater(RenderPixel().g, 0.8f);
            Assert.AreNotEqual(rendered, Time.renderedFrameCount);
            consumer.Tick();
            Assert.AreEqual(1, proof.Submissions, "Missed frame tail must be retried.");
            Assert.AreEqual(3, backend.HeldCount);

            Assert.True(consumer.TryGetMatchedFrame(1, 77, 1, out var photo));
            Assert.AreSame(old, photo.Texture);
            proof.Complete = true;
            consumer.Tick();
            Assert.True(consumer.TryGetMatchedFrame(1, 77, 1, out _), "Reborrowing invalidates a delayed proof.");
            Assert.False(consumer.TryGetMatchedFrame(2, 77, 1, out _), "Only the unchanged ticket may retire.");
        }

        private Color RenderPixel()
        {
            Canvas.ForceUpdateCanvases();
            camera.Render();
            var previous = RenderTexture.active;
            try
            {
                RenderTexture.active = graphicsTarget;
                pixel.ReadPixels(new Rect(8, 8, 1, 1), 0, 0);
                return pixel.GetPixel(0, 0);
            }
            finally { RenderTexture.active = previous; }
        }

        private static void Paint(RenderTexture texture, Color color)
        {
            var previous = RenderTexture.active;
            try { RenderTexture.active = texture; GL.Clear(false, true, color); }
            finally { RenderTexture.active = previous; }
        }
    }
}
