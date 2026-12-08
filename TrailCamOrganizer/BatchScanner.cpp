#include "BatchScanner.h"
#include <algorithm>
#include <cwctype>
#include <fstream>
#include <thread>
#include <stdexcept>
#include <windows.h>
namespace fs = std::filesystem;
namespace trailcam {
void ScanFolder(const fs::path& root, bool recursive, unsigned workers, ScanState& s) noexcept {
    try {
        std::vector<fs::path> files;
        auto add = [&](const fs::directory_entry& e) {
            if (!e.is_regular_file() || e.is_symlink()) return;
            auto ext = e.path().extension().wstring();
            for (auto& c : ext) c = static_cast<wchar_t>(std::towlower(c));
            if (ext == L".mp4") files.push_back(e.path());
        };
        if (recursive) {
            for (const auto& e : fs::recursive_directory_iterator(root)) { if (s.cancel) break; add(e); }
        } else {
            for (const auto& e : fs::directory_iterator(root)) { if (s.cancel) break; add(e); }
        }
        std::sort(files.begin(), files.end());
        s.total = files.size();
        std::vector<ScanRow> slots(files.size());
        std::atomic<size_t> next{0};
        {
            std::vector<std::jthread> pool;
            for (unsigned w = 0; w < workers; ++w) pool.emplace_back([&] {
                while (!s.cancel) {
                    const auto i = next.fetch_add(1);
                    if (i >= files.size()) break;
                    try {
                        slots[i].path = files[i];
                        slots[i].ocr = ReadTimestamp(files[i]);
                        { std::lock_guard lock(s.pendingMutex); s.pending.push_back(slots[i]); }
                    } catch (...) {
                        s.cancel = true;
                        break;
                    }
                    ++s.completed;
                }
            });
        }
        for (auto& row : slots) if (!row.path.empty()) s.rows.push_back(std::move(row));
        std::sort(s.rows.begin(), s.rows.end(), [](const ScanRow& a, const ScanRow& b) {
            if (a.ocr.ok() != b.ocr.ok()) return a.ocr.ok();
            if (a.ocr.timestamp != b.ocr.timestamp) return a.ocr.timestamp < b.ocr.timestamp;
            return a.path < b.path;
        });
        s.cancelled = s.cancel;
    } catch (const std::exception& e) { std::string msg=e.what(); s.error.assign(msg.begin(),msg.end()); }
    catch (...) { s.error=L"Unexpected scan error"; }
    s.done = true;
}
namespace {
std::string utf8(const std::wstring& s) {
    if (s.empty()) return {};
    int n=WideCharToMultiByte(CP_UTF8,0,s.data(),static_cast<int>(s.size()),nullptr,0,nullptr,nullptr);
    if (!n) throw std::runtime_error("UTF-8 conversion failed");
    std::string out(n,'\0');
    WideCharToMultiByte(CP_UTF8,0,s.data(),static_cast<int>(s.size()),out.data(),n,nullptr,nullptr);
    return out;
}
std::string field(const std::wstring& s) {
    std::string out="\""; for(char c:utf8(s)) { if(c=='\"') out+='\"'; out+=c; } return out+'\"';
}
}
void ExportCsv(const fs::path& target, const std::vector<ScanRow>& rows) {
    std::ofstream out(target,std::ios::binary|std::ios::trunc);
    if (!out) throw std::runtime_error("Cannot open CSV");
    out << "\xEF\xBB\xBFOriginalPath,DetectedTimestamp,ProposedName,Status,Error\r\n";
    for(const auto& r:rows) out<<field(r.path.wstring())<<','<<field(r.ocr.timestamp)<<','<<field(r.ocr.proposedName)<<','<<(r.ocr.ok()?"OK":"FAILED")<<','<<field(r.ocr.error)<<"\r\n";
    out.close(); if(!out) throw std::runtime_error("CSV write failed");
}
}
