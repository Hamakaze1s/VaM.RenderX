// Included at the end of nr_feature.cpp. No borrowed pointers cross the ABI.
// -1 busy, 0 no failure, 1 load/create, 2 evaluation, 3 other.
#include <cstring>
extern "C" __declspec(dllexport) int __cdecl OFXR_RenderXNrStatusV9(
    unsigned int* init, unsigned int* create) noexcept {
    if (!init || !create) return -1;
    *init = *create = 0;
    std::unique_lock<std::mutex> lock(DlssNr::g_nrMutex, std::try_to_lock);
    if (!lock) return -1;
    if (!g_runtime.failed) return *DlssNr::FailureReason() ? 3 : 0;
    const char* reason = g_runtime.reason;
    if (reason && std::strstr(reason, "the model would not initialise")) {
        if (g_runtime.lastInit) *init = static_cast<unsigned int>(*g_runtime.lastInit);
        if (*init == 1 && g_runtime.lastCreate) *create = static_cast<unsigned int>(*g_runtime.lastCreate);
        return 1;
    }
    return reason && std::strstr(reason, "the model refused to run") ? 2 : 3;
}
