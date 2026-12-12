using System;
using HumanVision;
using HumanVision.Demo;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace HumanVisionAcceptance
{
    // 预览使用实际图像平面，黑边不参与归一化。每个区域都在场景里持有独立的缩放角标。
    public sealed class RuntimePrefabRegionDrag : MonoBehaviour, IPointerDownHandler, IBeginDragHandler,
        IDragHandler, IEndDragHandler, ICancelHandler
    {
        [SerializeField] private RuntimePrefabAcceptance owner;
        [SerializeField] private int slot;
        [SerializeField] private RectTransform corner;
        private Rect start;
        private Vector2 origin, planeSize;
        private bool active, resize;
        private int pointer;
        private RectTransform Plane => (RectTransform)transform.parent;

        public void OnPointerDown(PointerEventData data)
        {
            if (data.button == PointerEventData.InputButton.Left && EventSystem.current != null)
                EventSystem.current.SetSelectedGameObject(gameObject, data);
        }

        public void OnBeginDrag(PointerEventData data)
        {
            if (active || data.button != PointerEventData.InputButton.Left ||
                !Point(data.pressPosition, data.pressEventCamera, out origin) ||
                !owner.BeginRegionDrag(this, slot, out start)) return;
            pointer = data.pointerId;
            planeSize = Plane.rect.size;
            resize = RectTransformUtility.RectangleContainsScreenPoint(corner, data.pressPosition, data.pressEventCamera);
            active = true;
            owner.ShowRegionAction(slot, resize);
        }

        private bool Point(Vector2 screen, Camera camera, out Vector2 point)
        {
            point = default;
            var bounds = Plane.rect;
            if (bounds.width <= 0 || bounds.height <= 0 ||
                !RectTransformUtility.ScreenPointToLocalPointInRectangle(Plane, screen, camera, out var local)) return false;
            point = new Vector2((local.x - bounds.xMin) / bounds.width, (bounds.yMax - local.y) / bounds.height);
            return true;
        }

        public void OnDrag(PointerEventData data) => UpdateDrag(data, false);
        public void OnEndDrag(PointerEventData data) => UpdateDrag(data, true);

        private void UpdateDrag(PointerEventData data, bool finish)
        {
            if (!active || pointer != data.pointerId) return;
            if (planeSize != Plane.rect.size || !Point(data.position, data.pressEventCamera, out var point)) {
                Cancel();
                return;
            }
            var draft = HumanVisionSettingsRegionHandle.MoveOrResize(start, point - origin, resize);
            if (finish) active = false;
            if (!owner.UpdateRegionDrag(this, slot, draft, finish)) active = false;
        }

        private void Cancel()
        {
            if (!active) return;
            active = false;
            if (owner != null) owner.CancelRegionDrag(this, slot);
        }

        private void OnDisable() => Cancel();
        private void OnApplicationFocus(bool focus) { if (!focus) Cancel(); }
        public void OnCancel(BaseEventData data) => Cancel();
    }

    public sealed partial class RuntimePrefabAcceptance
    {
        [SerializeField] private Text versionLabel;
        [SerializeField] private Text regionHint;
        private RuntimePrefabRegionDrag editingRegion;
        private HumanVisionSdkConfiguration editingConfig;
        private const string RegionInstructions = "拖动框内移动  ·  拖右下角缩放";

        private bool CanEditRegions => recognition != null && recognition.UseRegions && interactive != null &&
            !operating && !campaignRunning && !photoCaptureActive && !basicOptionsOpen &&
            !connectionDialog.gameObject.activeSelf;

        internal bool BeginRegionDrag(RuntimePrefabRegionDrag handle, int index, out Rect initial)
        {
            initial = default;
            if (editingRegion != null || !CanEditRegions || (uint)index >= recognition.Regions.Length) return false;
            editingRegion = handle;
            editingConfig = recognition;
            initial = recognition.Regions[index];
            return true;
        }

        internal void ShowRegionAction(int index, bool resize)
        {
            regionHint.text = $"区域 {index + 1}  ·  {(resize ? "调整大小" : "移动")}，松开应用";
        }

        private void DrawRegion(int index, Rect region)
        {
            displayedRegions[index] = region;
            Place(regionViews[index], new Vector2(region.xMin, 1f - region.yMax),
                new Vector2(region.xMax, 1f - region.yMin), Vector2.zero, Vector2.zero);
        }

        internal void CancelRegionDrag(RuntimePrefabRegionDrag handle, int index)
        {
            if (editingRegion != handle) return;
            editingRegion = null;
            editingConfig = null;
            if (recognition != null && recognition.UseRegions && index < recognition.Regions.Length)
                DrawRegion(index, recognition.Regions[index]);
            if (regionHint != null) regionHint.text = RegionInstructions;
        }

        internal bool UpdateRegionDrag(RuntimePrefabRegionDrag handle, int index, Rect draft, bool finish)
        {
            if (editingRegion != handle) return false;
            if (recognition != editingConfig || !CanEditRegions) {
                CancelRegionDrag(handle, index);
                return false;
            }
            // 拖动只更新框，松手时才向 SDK 提交一次完整配置，避免每帧使推理结果失效。
            if (!finish) {
                DrawRegion(index, draft);
                return true;
            }
            CancelRegionDrag(handle, index);
            if (recognition.Regions[index] == draft) return true;
            var next = recognition.Clone();
            next.Regions[index] = draft;
            try { next.Validate(); }
            catch (ArgumentException) {
                regionHint.text = "区域越界或重叠，已恢复原位置";
                return false;
            }

            var sdk = view != null ? view.Sdk : null;
            if (sdk != null && sdk.IsInitialized && !sdk.TryApplyConfiguration(next)) {
                regionHint.text = "应用失败，已恢复原位置";
                status = diagnostics.Redact(sdk.LastError);
                return false;
            }
            recognition = next;
            startup.Recognition = next.Clone();
            interactive.Data.Recognition = next.Clone();
            DrawRegion(index, draft);
            status = $"已更新区域 {index + 1}";
            nextStatusAt = 0;
            return true;
        }
    }
}
