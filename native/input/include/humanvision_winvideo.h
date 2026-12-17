#pragma once
#include "humanvision_input.h"
#ifdef __cplusplus
extern "C" {
#endif
/* 可选 Windows 模块。所有结构按 x64 默认对齐，不改变原 Input API。 */
typedef struct HVW_ConfigV1 {
    uint32_t size, version, mode, fallback, shared, preview, max_width, max_height;
    uint64_t session;
    const char *adapter_id, *url;
} HVW_ConfigV1;
typedef struct HVW_FrameV1 {
    uint32_t size, version, width, height;
    uint64_t session, generation, sequence;
    int64_t decoded_us, pts_us, age_us;
    void* view;
    int32_t lease;
    uint32_t cpu_bytes;
} HVW_FrameV1;
HV_INPUT_API int HV_INPUT_CALL HVW_EnumerateV1(char* text, uint32_t capacity);
/* 位 0 为双端完成事件，位 1 为 Unity 兼容上传方向，位 2 为导入失败反馈，位 3 为纹理接口，位 4 为颜色布局。 */
HV_INPUT_API uint32_t HV_INPUT_CALL HVW_CapabilitiesV1(void);
HV_INPUT_API int HV_INPUT_CALL HVW_CreateV1(const HVW_ConfigV1* config);
/* 布局 0 为 sRGB 视图，1 为 Gamma 空间 UNORM，2 为旧版 Unity 的显式 sRGB 纹理。 */
HV_INPUT_API int HV_INPUT_CALL HVW_CreateUnityV1(const HVW_ConfigV1* config, uint32_t layout);
HV_INPUT_API void HV_INPUT_CALL HVW_CloseV1(uint64_t session);
HV_INPUT_API int HV_INPUT_CALL HVW_ReadV1(uint64_t session, uint64_t after, HVW_FrameV1* frame, void* cpu, uint32_t capacity);
/* 兼容传输直接写 Unity 自下而上的 RGBA，原分析帧和 HVW_ReadV1 仍为左上原点。 */
HV_INPUT_API int HV_INPUT_CALL HVW_ReadUnityV1(uint64_t session, uint64_t after, HVW_FrameV1* frame, void* cpu, uint32_t capacity);
/* 仅此入口的 view 是借用的 ID3D11Texture2D，其他读取入口返回 ID3D11ShaderResourceView。 */
HV_INPUT_API int HV_INPUT_CALL HVW_ReadUnityTextureV1(uint64_t session, uint64_t after, HVW_FrameV1* frame, void* cpu, uint32_t capacity);
HV_INPUT_API void HV_INPUT_CALL HVW_ReportImportFailureV1(uint64_t session);
HV_INPUT_API void HV_INPUT_CALL HVW_MatchV1(uint64_t session, int enabled);
HV_INPUT_API int HV_INPUT_CALL HVW_StatusV1(uint64_t session, char* text, uint32_t capacity);
HV_INPUT_API void* HV_INPUT_CALL HVW_RetireEventV1(void);
HV_INPUT_API int HV_INPUT_CALL HVW_ModuleV1(void* path_utf16, uint32_t length);
#ifdef __cplusplus
}
#endif
