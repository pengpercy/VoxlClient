#include <stdint.h>
#include <stdlib.h>
#include <string.h>

#include <freerdp/freerdp.h>
#include <freerdp/gdi/gdi.h>
#include <freerdp/input.h>
#include <freerdp/settings.h>
#include <freerdp/update.h>
#include <winpr/synch.h>

#if defined(_WIN32)
#define VOXL_RDP_EXPORT __declspec(dllexport)
#else
#define VOXL_RDP_EXPORT __attribute__((visibility("default")))
#endif

typedef void (*voxl_rdp_frame_cb)(void* userdata, int32_t width, int32_t height);
typedef void (*voxl_rdp_status_cb)(void* userdata, const char* status);

typedef struct VoxlRdpContext
{
    rdpContext base;
    void* userdata;
    voxl_rdp_frame_cb on_frame;
    voxl_rdp_status_cb on_status;
    BOOL ignore_cert;
    char* username;
    char* password;
    char* domain;
    CRITICAL_SECTION fb_lock;
    int32_t fb_width;
    int32_t fb_height;
    int32_t fb_stride;
    uint8_t* fb_copy;
} VoxlRdpContext;

static BOOL voxl_rdp_post_connect(freerdp* instance)
{
    VoxlRdpContext* ctx = (VoxlRdpContext*)instance->context;
    if (!gdi_init(instance, PIXEL_FORMAT_BGRA32))
        return FALSE;
    if (ctx->on_status)
        ctx->on_status(ctx->userdata, "connected");
    return TRUE;
}

static void voxl_rdp_post_disconnect(freerdp* instance)
{
    gdi_free(instance);
}

static BOOL voxl_rdp_end_paint(rdpContext* context)
{
    VoxlRdpContext* ctx = (VoxlRdpContext*)context;
    rdpGdi* gdi = context->gdi;
    if (!gdi || !gdi->primary_buffer || gdi->width <= 0 || gdi->height <= 0)
        return TRUE;

    int32_t w = (int32_t)gdi->width;
    int32_t h = (int32_t)gdi->height;
    int32_t stride = (int32_t)gdi->stride;
    size_t size = (size_t)stride * (size_t)h;

    EnterCriticalSection(&ctx->fb_lock);
    if (!ctx->fb_copy || ctx->fb_width != w || ctx->fb_height != h || ctx->fb_stride != stride)
    {
        uint8_t* next = (uint8_t*)realloc(ctx->fb_copy, size);
        if (!next)
        {
            LeaveCriticalSection(&ctx->fb_lock);
            return FALSE;
        }
        ctx->fb_copy = next;
        ctx->fb_width = w;
        ctx->fb_height = h;
        ctx->fb_stride = stride;
    }
    memcpy(ctx->fb_copy, gdi->primary_buffer, size);
    LeaveCriticalSection(&ctx->fb_lock);

    if (ctx->on_frame)
        ctx->on_frame(ctx->userdata, w, h);
    return TRUE;
}

static BOOL voxl_rdp_authenticate(freerdp* instance, char** username, char** password, char** domain)
{
    VoxlRdpContext* ctx = (VoxlRdpContext*)instance->context;
    if (ctx->username && ctx->username[0])
        *username = _strdup(ctx->username);
    if (ctx->password && ctx->password[0])
        *password = _strdup(ctx->password);
    if (ctx->domain && ctx->domain[0])
        *domain = _strdup(ctx->domain);
    return TRUE;
}

static DWORD voxl_rdp_verify_cert_ex(
    freerdp* instance,
    const char* host, UINT16 port,
    const char* common_name, const char* subject,
    const char* issuer, const char* fingerprint,
    DWORD flags)
{
    (void)host; (void)port; (void)common_name; (void)subject;
    (void)issuer; (void)fingerprint; (void)flags;
    VoxlRdpContext* ctx = (VoxlRdpContext*)instance->context;
    /* 1 = accept temporarily, 0 = reject */
    return ctx->ignore_cert ? 1 : 0;
}

static DWORD voxl_rdp_verify_changed_cert_ex(
    freerdp* instance,
    const char* host, UINT16 port,
    const char* common_name, const char* subject,
    const char* issuer, const char* new_fingerprint,
    const char* old_subject, const char* old_issuer,
    const char* old_fingerprint, DWORD flags)
{
    (void)host; (void)port; (void)common_name; (void)subject;
    (void)issuer; (void)new_fingerprint; (void)old_subject;
    (void)old_issuer; (void)old_fingerprint; (void)flags;
    VoxlRdpContext* ctx = (VoxlRdpContext*)instance->context;
    return ctx->ignore_cert ? 1 : 0;
}

static BOOL voxl_rdp_pre_connect(freerdp* instance)
{
    if (!instance || !instance->context || !instance->context->update)
        return FALSE;
    instance->context->update->EndPaint = voxl_rdp_end_paint;
    return TRUE;
}

VOXL_RDP_EXPORT void* voxl_rdp_create(
    const char* host,
    uint32_t port,
    const char* username,
    const char* password,
    const char* domain,
    uint32_t width,
    uint32_t height,
    int32_t ignore_cert,
    voxl_rdp_frame_cb on_frame,
    voxl_rdp_status_cb on_status,
    void* userdata)
{
    freerdp* instance = freerdp_new();
    if (!instance)
        return NULL;

    instance->ContextSize = sizeof(VoxlRdpContext);
    instance->PreConnect = voxl_rdp_pre_connect;
    instance->PostConnect = voxl_rdp_post_connect;
    instance->PostDisconnect = voxl_rdp_post_disconnect;
    instance->Authenticate = voxl_rdp_authenticate;
    instance->VerifyCertificateEx = voxl_rdp_verify_cert_ex;
    instance->VerifyChangedCertificateEx = voxl_rdp_verify_changed_cert_ex;

    if (!freerdp_context_new(instance))
    {
        freerdp_free(instance);
        return NULL;
    }

    VoxlRdpContext* ctx = (VoxlRdpContext*)instance->context;
    InitializeCriticalSection(&ctx->fb_lock);
    ctx->userdata = userdata;
    ctx->on_frame = on_frame;
    ctx->on_status = on_status;
    ctx->ignore_cert = ignore_cert ? TRUE : FALSE;
    ctx->username = username ? _strdup(username) : NULL;
    ctx->password = password ? _strdup(password) : NULL;
    ctx->domain = domain ? _strdup(domain) : NULL;

    rdpSettings* settings = instance->context->settings;
    freerdp_settings_set_string(settings, FreeRDP_ServerHostname, host ? host : "");
    freerdp_settings_set_uint32(settings, FreeRDP_ServerPort, port > 0 ? port : 3389);
    if (username && username[0])
        freerdp_settings_set_string(settings, FreeRDP_Username, username);
    if (password && password[0])
        freerdp_settings_set_string(settings, FreeRDP_Password, password);
    if (domain && domain[0])
        freerdp_settings_set_string(settings, FreeRDP_Domain, domain);
    freerdp_settings_set_uint32(settings, FreeRDP_DesktopWidth, width >= 320 ? width : 1280);
    freerdp_settings_set_uint32(settings, FreeRDP_DesktopHeight, height >= 240 ? height : 800);
    freerdp_settings_set_uint32(settings, FreeRDP_ColorDepth, 32);
    freerdp_settings_set_bool(settings, FreeRDP_IgnoreCertificate, ignore_cert ? TRUE : FALSE);
    freerdp_settings_set_bool(settings, FreeRDP_NegotiateSecurityLayer, TRUE);
    freerdp_settings_set_bool(settings, FreeRDP_NlaSecurity, TRUE);
    freerdp_settings_set_bool(settings, FreeRDP_TlsSecurity, TRUE);
    freerdp_settings_set_bool(settings, FreeRDP_RdpSecurity, TRUE);
    return instance;
}

VOXL_RDP_EXPORT int32_t voxl_rdp_connect(void* handle)
{
    if (!handle) return 0;
    return freerdp_connect((freerdp*)handle) ? 1 : 0;
}

VOXL_RDP_EXPORT int32_t voxl_rdp_poll(void* handle, uint32_t timeout_ms)
{
    if (!handle) return -1;
    freerdp* instance = (freerdp*)handle;
    if (freerdp_shall_disconnect_context(instance->context))
        return 0;

    HANDLE handles[64];
    DWORD count = freerdp_get_event_handles(instance->context, handles, 64);
    if (count == 0)
        return -1;

    DWORD status = WaitForMultipleObjects(count, handles, FALSE, timeout_ms);
    if (status == WAIT_FAILED)
        return -1;

    if (!freerdp_check_event_handles(instance->context))
        return -1;

    return freerdp_shall_disconnect_context(instance->context) ? 0 : 1;
}

VOXL_RDP_EXPORT int32_t voxl_rdp_copy_frame(
    void* handle,
    uint8_t* dst_ptr,
    int32_t dst_stride,
    int32_t dst_width,
    int32_t dst_height)
{
    if (!handle || !dst_ptr || dst_width <= 0 || dst_height <= 0 || dst_stride <= 0)
        return 0;
    VoxlRdpContext* ctx = (VoxlRdpContext*)((freerdp*)handle)->context;
    EnterCriticalSection(&ctx->fb_lock);
    if (!ctx->fb_copy || ctx->fb_width <= 0 || ctx->fb_height <= 0)
    {
        LeaveCriticalSection(&ctx->fb_lock);
        return 0;
    }

    int32_t copy_w = ctx->fb_width < dst_width ? ctx->fb_width : dst_width;
    int32_t copy_h = ctx->fb_height < dst_height ? ctx->fb_height : dst_height;
    size_t row_bytes = (size_t)copy_w * 4;
    for (int32_t y = 0; y < copy_h; y++)
    {
        uint8_t* src = ctx->fb_copy + (size_t)y * (size_t)ctx->fb_stride;
        uint8_t* dst = dst_ptr + (size_t)y * (size_t)dst_stride;
        memcpy(dst, src, row_bytes);
        for (int32_t x = 3; x < copy_w * 4; x += 4)
            dst[x] = 255;
    }
    LeaveCriticalSection(&ctx->fb_lock);
    return 1;
}

VOXL_RDP_EXPORT void voxl_rdp_get_size(void* handle, int32_t* out_width, int32_t* out_height)
{
    if (!handle) { if (out_width) *out_width = 0; if (out_height) *out_height = 0; return; }
    VoxlRdpContext* ctx = (VoxlRdpContext*)((freerdp*)handle)->context;
    EnterCriticalSection(&ctx->fb_lock);
    if (out_width) *out_width = ctx->fb_width;
    if (out_height) *out_height = ctx->fb_height;
    LeaveCriticalSection(&ctx->fb_lock);
}

VOXL_RDP_EXPORT uint32_t voxl_rdp_last_error(void* handle)
{
    if (!handle) return 0;
    return freerdp_get_last_error(((freerdp*)handle)->context);
}

VOXL_RDP_EXPORT void voxl_rdp_mouse(void* handle, uint16_t flags, uint16_t x, uint16_t y)
{
    if (!handle) return;
    freerdp_input_send_mouse_event(((freerdp*)handle)->context->input, flags, x, y);
}

VOXL_RDP_EXPORT void voxl_rdp_unicode_key(void* handle, uint16_t code, int32_t down)
{
    if (!handle) return;
    uint16_t flags = down ? KBD_FLAGS_DOWN : KBD_FLAGS_RELEASE;
    freerdp_input_send_unicode_keyboard_event(((freerdp*)handle)->context->input, flags, code);
}

VOXL_RDP_EXPORT void voxl_rdp_scancode_key(void* handle, uint32_t scancode, int32_t down)
{
    if (!handle) return;
    freerdp_input_send_keyboard_event_ex(((freerdp*)handle)->context->input, down ? TRUE : FALSE, FALSE, scancode);
}

VOXL_RDP_EXPORT void voxl_rdp_disconnect(void* handle)
{
    if (!handle) return;
    freerdp_disconnect((freerdp*)handle);
}

VOXL_RDP_EXPORT void voxl_rdp_destroy(void* handle)
{
    if (!handle) return;
    freerdp* instance = (freerdp*)handle;
    VoxlRdpContext* ctx = (VoxlRdpContext*)instance->context;
    if (ctx)
    {
        free(ctx->fb_copy);
        ctx->fb_copy = NULL;
        free(ctx->username);
        free(ctx->password);
        free(ctx->domain);
        DeleteCriticalSection(&ctx->fb_lock);
    }
    freerdp_context_free(instance);
    freerdp_free(instance);
}
