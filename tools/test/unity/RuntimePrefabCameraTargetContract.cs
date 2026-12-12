#if UNITY_EDITOR
using System;
using System.Linq;
using System.Reflection;
using UnityEngine;

// 在已导入 Runtime Prefab Acceptance 的图形编辑器运行，直接检查样例的真实相机目标。
public static class RuntimePrefabCameraTargetContract
{
    public static void Run()
    {
        const BindingFlags instance = BindingFlags.Instance | BindingFlags.NonPublic;
        var type = AppDomain.CurrentDomain.GetAssemblies()
            .Select(a => a.GetType("HumanVisionAcceptance.RuntimePrefabSceneSkeleton"))
            .Single(t => t != null);
        var root = new GameObject("Skeleton camera target contract");
        var renderer = (IDisposable)Activator.CreateInstance(type, true);
        var camera = root.AddComponent<Camera>();
        camera.enabled = false;
        try
        {
            type.GetField("skeletonCamera", instance).SetValue(renderer, camera);
            var ensure = type.GetMethod("EnsureOutput", instance);
            RenderTexture Check(int w, int h)
            {
                if (!(bool)ensure.Invoke(renderer, new object[] { w, h }))
                    throw new InvalidOperationException("Skeleton render texture creation failed.");
                var target = camera.targetTexture;
                if (target == null || !target.IsCreated() || target.depth < 16)
                    throw new InvalidOperationException("URP Render Graph requires depth on the skeleton camera target.");
                return target;
            }
            var landscape = Check(3840, 2160);
            if (landscape.width != 1920 || landscape.height != 1080 || Check(3840, 2160) != landscape)
                throw new InvalidOperationException("Expected a reused 1920 x 1080 overlay.");
            var portrait = Check(1080, 1920);
            if (portrait.width != 1080 || portrait.height != 1920)
                throw new InvalidOperationException("Overlay resize failed.");
            Debug.Log("Skeleton camera targets PASS, depth=" + portrait.depth);
        }
        finally
        {
            // 只测试输出目标，不构造或替代骨骼数据。
            type.GetMethod("ReleaseOutput", instance).Invoke(renderer, null);
            type.GetField("skeletonCamera", instance).SetValue(renderer, null);
            renderer.Dispose();
            UnityEngine.Object.DestroyImmediate(root);
        }
    }
}
#endif
