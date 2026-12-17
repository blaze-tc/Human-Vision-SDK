#if UNITY_EDITOR_WIN
using System;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace HumanVision.Editor
{
    [CustomPropertyDrawer(typeof(WindowsVideoSettings))]
    public sealed class WindowsVideoSettingsDrawer : PropertyDrawer
    {
        private static WindowsVideoAdapter[] devices;
        private static string error;
        private static float Line => EditorGUIUtility.singleLineHeight + EditorGUIUtility.standardVerticalSpacing;

        public override float GetPropertyHeight(SerializedProperty property, GUIContent label)
        {
            return Line * (8 + (devices?.Length ?? 0));
        }

        public override void OnGUI(Rect position, SerializedProperty property, GUIContent label)
        {
            var row = new Rect(position.x, position.y, position.width, EditorGUIUtility.singleLineHeight);
            EditorGUI.LabelField(row, "Windows 独立 RTSP 视频", EditorStyles.boldLabel);
            void Draw(string field, string title)
            {
                row.y += Line;
                EditorGUI.PropertyField(row, property.FindPropertyRelative(field), new GUIContent(title));
            }
            Draw("Mode", "解码模式");
            row.y += Line;
            if (GUI.Button(row, "枚举本机显卡和 4K 解码能力"))
            {
                try { devices = WindowsVideoSettings.EnumerateAdapters(); error = null; }
                catch (Exception e) { devices = null; error = e.Message; }
            }
            var id = property.FindPropertyRelative("PreferredAdapterId");
            if (devices == null) Draw("PreferredAdapterId", "手动设备标识");
            else
            {
                row.y += Line;
                var candidates = devices.Where(x => !string.IsNullOrEmpty(x.Id)).ToArray();
                var names = new[] { string.IsNullOrEmpty(id.stringValue) ? "未指定" : "已保存 " + id.stringValue }
                    .Concat(candidates.Select(x => x.Name + "  " + x.Id)).ToArray();
                int current = Array.FindIndex(candidates, x => x.Id == id.stringValue) + 1;
                EditorGUI.BeginChangeCheck();
                int next = EditorGUI.Popup(row, "手动指定显卡", current, names);
                if (EditorGUI.EndChangeCheck() && next > 0) id.stringValue = candidates[next - 1].Id;
                foreach (var item in devices)
                {
                    row.y += Line;
                    string value = $"{item.DeviceType} {item.Name} | {item.DedicatedMiB}/{item.SharedMiB} MiB | " +
                        $"AVC {item.H264At4K} HEVC {item.H265At4K} Main10 {item.Main10At4K} | {item.RendererMatch} | {item.Driver} | LUID {item.SessionLuid}";
                    EditorGUI.LabelField(row, new GUIContent(value, value));
                }
            }
            Draw("AllowHardwareFallback", "允许回退");
            Draw("EnableGpuTextureSharing", "GPU 纹理共享");
            Draw("PreviewSize", "Windows 预览上限");
            row.y += Line;
            EditorGUI.LabelField(row, error ?? "共享以实流为准。匹配拍照期间保留原画。", EditorStyles.miniLabel);
        }
    }
}
#endif
