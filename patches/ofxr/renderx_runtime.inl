#include <bcrypt.h>
#include <fstream>
#pragma comment(lib, "bcrypt.lib")

namespace rx_runtime {
static bool verified(const std::filesystem::path& file) {
    std::ifstream stream(file, std::ios::binary);
    if (!stream) return false;
    BCRYPT_ALG_HANDLE algorithm{};
    BCRYPT_HASH_HANDLE hash{};
    if (BCryptOpenAlgorithmProvider(&algorithm, BCRYPT_SHA256_ALGORITHM, nullptr, 0) < 0) return false;
    bool ok = BCryptCreateHash(algorithm, &hash, nullptr, 0, nullptr, 0, 0) >= 0;
    std::array<unsigned char, 65536> buffer{};
    while (ok && stream.read(reinterpret_cast<char*>(buffer.data()), buffer.size()).gcount())
        ok = BCryptHashData(hash, buffer.data(), static_cast<ULONG>(stream.gcount()), 0) >= 0;
    std::array<unsigned char, 32> digest{};
    ok = ok && stream.eof() && !stream.bad() && BCryptFinishHash(hash, digest.data(), 32, 0) >= 0;
    if (hash) BCryptDestroyHash(hash);
    BCryptCloseAlgorithmProvider(algorithm, 0);
    constexpr unsigned char expected[] = {
        0xcd,0xfa,0x6c,0x1e,0xc7,0x84,0x86,0x71,0x82,0x16,0x4c,0x78,0x36,0xf3,0x24,0xf0,
        0x87,0xb5,0xc9,0xf3,0x74,0xd0,0xc9,0xfe,0x46,0xf5,0x49,0x99,0xfe,0xab,0xf3,0xed};
    return ok && std::equal(digest.begin(),digest.end(),expected);
}
// Freeze the choice on first lookup. No configurable DLL paths.
static const std::filesystem::path& selected() {
    static const auto path = []() -> std::filesystem::path {
        const auto exe = Util::ExePath();
        if (_wcsicmp(exe.filename().c_str(),L"VaM.exe")) return {};
        const auto root = exe.parent_path() / L"BepInEx" / L"RenderX.NR";
        std::error_code ec;
        if (!std::filesystem::is_regular_file(root / L"use-shortfuse", ec)) return {};
        auto sf = root / L"ShortFuse" / L"nvngx_dlssnr.dll";
        if (std::filesystem::file_size(sf,ec) != 276162560 || ec || !verified(sf)) return {};
        return sf;
    }();
    return path;
}
}
extern "C" __declspec(dllexport) int __cdecl OFXR_RenderXRuntimeV8() {
    return rx_runtime::selected().empty() ? 0 : 1;
}
