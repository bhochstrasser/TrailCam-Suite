#pragma once
#include "OcrEngine.h"
#include <atomic>
#include <mutex>
#include <vector>
#include <filesystem>
#include <string>
namespace trailcam {
struct ScanRow { std::filesystem::path path; OcrResult ocr; };
struct ScanState {
    std::atomic<size_t> total{0}, completed{0};
    std::atomic<bool> cancel{false}, done{false};
    std::vector<ScanRow> rows; // Read only after done becomes true.
    std::mutex pendingMutex;
    std::vector<ScanRow> pending; // UI drains under mutex.
    std::wstring error;
    bool cancelled = false;
};
void ScanFolder(const std::filesystem::path& root, bool recursive, unsigned workers, ScanState& state) noexcept;
void ExportCsv(const std::filesystem::path& target, const std::vector<ScanRow>& rows);
}
