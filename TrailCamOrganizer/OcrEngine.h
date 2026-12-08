#pragma once
#include <filesystem>
#include <string>

namespace trailcam {
struct OcrResult {
    std::wstring timestamp;
    std::wstring proposedName;
    std::wstring error;
    bool ok() const { return error.empty() && !timestamp.empty(); }
};
struct OcrConfig {
    std::wstring ffmpeg=L"ffmpeg.exe", tesseract=L"C:\\Program Files\\Tesseract-OCR\\tesseract.exe";
    int x=980,y=1000,width=720,height=75,threshold=180;
};
OcrConfig GetOcrConfig();
void SetOcrConfig(const OcrConfig&);
std::wstring TestDependencies(const OcrConfig&);
std::wstring ExtractPreview(const OcrConfig&, const std::filesystem::path& video,const std::filesystem::path& output,bool enhanced);
OcrResult ReadTimestamp(const std::filesystem::path& video,const OcrConfig& config);
OcrResult ReadTimestamp(const std::filesystem::path& video);
}
