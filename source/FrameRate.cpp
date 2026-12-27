// The QuickMenu parent owns both pipes. Each request contains one decimal PID.
// Only the FrameView average render rate for that process is returned.
#define WIN32_LEAN_AND_MEAN
#define NOMINMAX
#include <windows.h>
#include <shlobj.h>
#include <cmath>
#include <cstdio>
#include <string>
#include <vector>
#include <FvSDK.h>

namespace {
bool failure(const char* stage, unsigned long code) {
    std::printf("ERROR %s %lu\n", stage, code);
    std::fflush(stdout);
    return false;
}

class FrameRate {
    HMODULE library = nullptr;
    FvSession session = nullptr;
    bool ready = false;
    bool started = false;
    LARGE_INTEGER frequency{};
    DWORD lastPid = 0;
    unsigned long long lastStamp = 0;
    std::vector<AvgFPS> buffer;

public:
    ~FrameRate() {
        if (started) FvSDK_StopSession(session);
        if (session) FvSDK_DestroySession(session);
        if (ready) FvSDK_Shutdown();
        if (library) FreeLibrary(library);
    }

    bool open() {
        // The SDK's static wrapper loads the DLL by name. Preload the installed
        // x64 client and keep the working directory and PATH out of DLL lookup.
        if (!SetDefaultDllDirectories(LOAD_LIBRARY_SEARCH_SYSTEM32 | LOAD_LIBRARY_SEARCH_USER_DIRS))
            return failure("Search", GetLastError());
        PWSTR root = nullptr;
        HRESULT hr = SHGetKnownFolderPath(FOLDERID_ProgramFilesX64, KF_FLAG_DEFAULT_PATH, nullptr, &root);
        if (FAILED(hr)) return failure("ProgramFiles", hr);
        std::wstring folder(root);
        CoTaskMemFree(root);
        folder += L"\\NVIDIA Corporation\\FrameViewSDK\\SDK\\Public_Release";
        if (!AddDllDirectory(folder.c_str())) return failure("Directory", GetLastError());
        library = LoadLibraryExW((folder + L"\\FvSDK_x64.dll").c_str(), nullptr,
                                 LOAD_LIBRARY_SEARCH_DLL_LOAD_DIR | LOAD_LIBRARY_SEARCH_SYSTEM32);
        if (!library) return failure("Library", GetLastError());
        if (!QueryPerformanceFrequency(&frequency)) return failure("Clock", GetLastError());

        FvStatus status = FvSDK_Initialize();
        if (status != FV_SUCCESS) return failure("Initialize", status);
        ready = true;
        status = FvSDK_CreateSession(&session);
        if (status != FV_SUCCESS || !session) return failure("CreateSession", status);
        status = FvSDK_StartSession(session);
        // FrameView can already be collecting. Use our own client handle in
        // that case, and only stop a session that we actually started.
        if (status != FV_SUCCESS && status != FV_SDK_SESSION_IN_PROGRESS)
            return failure("StartSession", status);
        started = status == FV_SUCCESS;
        FvMetricType metric = eAvgFPS;
        status = FvSDK_EnableMetrics(session, &metric, 1);
        if (status != FV_SUCCESS) return failure("EnableMetrics", status);
        return true;
    }

    bool sample(DWORD pid, double& fps) {
        FvStatus status = FvSDK_SampleData(session, FVSDK_SAMPLEDATA_DONOTWAIT);
        if (status != FV_SUCCESS && status != FV_MORE_DATA) return false;
        Samples samples;
        samples.type = eAvgFPS;
        status = FvSDK_ReadData(session, &samples, 1);
        if (status != FV_INSUFFICIENT_BUFFER && status != FV_MORE_DATA && status != FV_SUCCESS) return false;
        if (samples.mNumSamples == 0 || samples.mNumSamples > 4096) return false;
        buffer.assign(samples.mNumSamples, AvgFPS{});
        samples.mData = buffer.data();
        status = FvSDK_ReadData(session, &samples, 1);
        if (status != FV_SUCCESS || samples.mNumSamples > buffer.size()) return false;

        LARGE_INTEGER now{};
        QueryPerformanceCounter(&now);
        const auto time = static_cast<unsigned long long>(now.QuadPart);
        const auto maxAge = static_cast<unsigned long long>(frequency.QuadPart) * 2;
        const AvgFPS* latest = nullptr;
        for (size_t i = 0; i < samples.mNumSamples; ++i) {
            const auto& row = buffer[i];
            if (row.mFPS.PID != pid || row.mTimestamp > time || time - row.mTimestamp > maxAge ||
                (pid == lastPid && row.mTimestamp <= lastStamp) ||
                !std::isfinite(row.mFPS.AvgFPS) || row.mFPS.AvgFPS <= 0) continue;
            if (!latest || row.mTimestamp > latest->mTimestamp ||
                (row.mTimestamp == latest->mTimestamp && row.mFPS.AvgFPS > latest->mFPS.AvgFPS))
                latest = &row;
        }
        if (!latest) return false;
        lastPid = pid;
        lastStamp = latest->mTimestamp;
        fps = latest->mFPS.AvgFPS;
        return true;
    }
};
}

int main() {
    SetErrorMode(SEM_FAILCRITICALERRORS | SEM_NOOPENFILEERRORBOX | SEM_NOGPFAULTERRORBOX);
    FrameRate client;
    bool initialized = false;
    for (;;) {
        DWORD pid = 0;
        bool valid = true;
        int ch;
        while ((ch = std::getchar()) != '\n' && ch != EOF) {
            if (ch < '0' || ch > '9' || pid > (MAXDWORD - (ch - '0')) / 10) valid = false;
            else pid = 10 * pid + (ch - '0');
        }
        if (ch == EOF) break;
        double fps = 0;
        if (valid && pid && !initialized) {
            if (!client.open()) return 1;
            initialized = true;
        }
        if (valid && pid && client.sample(pid, fps)) std::printf("FPS %.3f\n", fps);
        else std::puts("IDLE");
        if (std::fflush(stdout) != 0) break;
    }
    return 0;
}
