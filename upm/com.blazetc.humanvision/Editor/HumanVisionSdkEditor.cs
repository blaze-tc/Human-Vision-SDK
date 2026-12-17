using UnityEditor;
using UnityEngine;

namespace HumanVision.Editor
{
    /// <summary>资产驱动的新总控只显示资产入口和显示映射；无资产的旧场景保留内嵌配置编辑。</summary>
    [CustomEditor(typeof(HumanVisionSdk))]
    public sealed class HumanVisionSdkEditor : UnityEditor.Editor
    {
        public override void OnInspectorGUI()
        {
            serializedObject.Update();
            bool hasSceneAsset = serializedObject.FindProperty("configurationAsset").objectReferenceValue != null;
            bool hasAsset = hasSceneAsset || HumanVisionSdkPreset.LoadProjectDefault() != null;
            if (hasAsset) DrawPropertiesExcluding(serializedObject, "options");
            else DrawPropertiesExcluding(serializedObject);
            serializedObject.ApplyModifiedProperties();
#if UNITY_EDITOR_WIN
            if (Application.isPlaying && target is HumanVisionSdk sdk && sdk.IsRunning)
            {
                var requested = sdk.ActiveConfiguration?.WindowsVideo;
                EditorGUILayout.LabelField("Windows 视频请求", requested?.Mode.ToString() ?? "未知");
                var preview = sdk.GetColorImageTex();
                string size = preview != null ? $"{preview.width}×{preview.height}" : "未知";
                EditorGUILayout.HelpBox(sdk.WindowsVideoDiagnostics + "\n" +
                    $"渲染 {SystemInfo.graphicsDeviceName}  识别 {sdk.RuntimeProfile}  识别设备未知  模型 {sdk.ActiveModelPack}\n" +
                    $"解码 {sdk.RtspDecodedInputSize}  预览 {size}  新结果 {sdk.FreshResultFps:F2}  输入 {sdk.InputPublicationFps:F2} FPS", MessageType.Info);
                var asset = sdk.ConfigurationAsset != null ? sdk.ConfigurationAsset : HumanVisionSdkPreset.LoadProjectDefault();
                if (asset != null && !sdk.Busy && GUILayout.Button("重新初始化并应用配置资产的视频选项"))
                    sdk.StartCoroutine(sdk.SwitchWindowsVideo(asset.CreateOptions().WindowsVideo));
            }
#endif
            if (hasSceneAsset) EditorGUILayout.HelpBox("启动参数来自场景配置资产。初始化代码可传入自己的启动参数。", MessageType.Info);
            else if (hasAsset) EditorGUILayout.HelpBox("未绑定场景资产。启动参数来自项目默认配置，可通过 HumanVision → Create Default SDK Configuration 选择。", MessageType.Info);
        }
    }
}
