#define WIN32_LEAN_AND_MEAN
#define NOMINMAX
#include <windows.h>
#include "OcrEngine.h"
#include <chrono>
#include <fstream>
#include <iterator>
#include <regex>
#include <stdexcept>
#include <vector>
#include <mutex>

namespace fs = std::filesystem;
namespace {
struct Handle {
    HANDLE h;
    explicit Handle(HANDLE value) : h(value) {}
    ~Handle() { if (h && h != INVALID_HANDLE_VALUE) CloseHandle(h); }
    Handle(const Handle&) = delete;
    Handle& operator=(const Handle&) = delete;
    bool valid() const { return h && h != INVALID_HANDLE_VALUE; }
};
// Quote arguments according to the Windows CRT command-line parsing rules.
std::wstring Quote(const std::wstring& s) {
    std::wstring out = L"\"";
    size_t slashes = 0;
    for (wchar_t c : s) {
        if (c == L'\\') { ++slashes; continue; }
        if (c == L'\"') { out.append(slashes * 2 + 1, L'\\'); }
        else { out.append(slashes, L'\\'); }
        slashes = 0; out += c;
    }
    out.append(slashes * 2, L'\\');
    return out + L'\"';
}
void Run(const fs::path& requested, const std::vector<std::wstring>& args, const fs::path& output) {
    fs::path exe=requested;
    if(!exe.is_absolute()){ wchar_t resolved[32768]{}; DWORD n=SearchPathW(nullptr,exe.c_str(),nullptr,32768,resolved,nullptr); if(!n||n>=32768)throw std::runtime_error("Executable not found"); exe=resolved; }
    static std::mutex spawnMutex;
    std::unique_lock lock(spawnMutex);
    SECURITY_ATTRIBUTES sa{sizeof(sa), nullptr, TRUE};
    Handle file(CreateFileW(output.c_str(), GENERIC_WRITE, FILE_SHARE_READ, &sa, CREATE_ALWAYS, FILE_ATTRIBUTE_NORMAL, nullptr));
    Handle err(CreateFileW(L"NUL", GENERIC_WRITE, FILE_SHARE_READ | FILE_SHARE_WRITE, &sa, OPEN_EXISTING, 0, nullptr));
    Handle in(CreateFileW(L"NUL", GENERIC_READ, FILE_SHARE_READ | FILE_SHARE_WRITE, &sa, OPEN_EXISTING, 0, nullptr));
    if (!file.valid() || !err.valid() || !in.valid()) throw std::runtime_error("Cannot open process streams");
    std::wstring cmd = Quote(exe.wstring());
    for (const auto& arg : args) cmd += L" " + Quote(arg);
    STARTUPINFOW si{}; si.cb = sizeof(si); si.dwFlags = STARTF_USESTDHANDLES;
    si.hStdInput = in.h; si.hStdOutput = file.h; si.hStdError = err.h;
    PROCESS_INFORMATION pi{};
    if (!CreateProcessW(exe.c_str(), cmd.data(), nullptr, nullptr, TRUE, CREATE_NO_WINDOW, nullptr, nullptr, &si, &pi))
        throw std::runtime_error("Cannot start external tool; Windows error " + std::to_string(GetLastError()));
    Handle process(pi.hProcess), thread(pi.hThread);
    // Prevent other parallel children from inheriting these streams.
    if (!SetHandleInformation(file.h, HANDLE_FLAG_INHERIT, 0) ||
        !SetHandleInformation(err.h, HANDLE_FLAG_INHERIT, 0) ||
        !SetHandleInformation(in.h, HANDLE_FLAG_INHERIT, 0)) {
        TerminateProcess(process.h, 1); WaitForSingleObject(process.h, 5000);
        throw std::runtime_error("Cannot clear stream inheritance");
    }
    lock.unlock();
    if (WaitForSingleObject(process.h, 60000) != WAIT_OBJECT_0) {
        TerminateProcess(process.h, 1); WaitForSingleObject(process.h, 5000);
        throw std::runtime_error("External tool timed out or wait failed");
    }
    DWORD code = 0;
    if (!GetExitCodeProcess(process.h, &code) || code != 0)
        throw std::runtime_error("External tool failed; exit code " + std::to_string(code));
}
struct TempFiles {
    fs::path text, image;
    TempFiles() {
        wchar_t dir[MAX_PATH + 1]{}, name[MAX_PATH + 1]{};
        DWORD n = GetTempPathW(MAX_PATH + 1, dir);
        if (!n || n > MAX_PATH || !GetTempFileNameW(dir, L"tco", 0, name)) throw std::runtime_error("Cannot create temporary file");
        text = name; image = text; image += L".png";
    }
    ~TempFiles() { std::error_code ec; fs::remove(image, ec); fs::remove(text, ec); }
};
}
namespace trailcam {
static OcrConfig config;
OcrConfig GetOcrConfig(){return config;}
void SetOcrConfig(const OcrConfig& c){config=c;}
static std::wstring Filter(const OcrConfig& c){
    if(c.x<0||c.y<0||c.width<2||c.height<2||c.threshold<0||c.threshold>255)throw std::runtime_error("Invalid crop settings");
    return L"crop="+std::to_wstring(c.width)+L":"+std::to_wstring(c.height)+L":"+std::to_wstring(c.x)+L":"+std::to_wstring(c.y)+L",format=gray,lut=y='if(gt(val,"+std::to_wstring(c.threshold)+L"),0,255)'";
}
std::wstring TestDependencies(const OcrConfig& c){try{TempFiles tmp;Run(c.ffmpeg,{L"-version"},tmp.text);Run(c.tesseract,{L"--version"},tmp.text);Run(c.tesseract,{L"--list-langs"},tmp.text);std::ifstream f(tmp.text);std::string line;while(std::getline(f,line)){if(!line.empty()&&line.back()=='\r')line.pop_back();if(line=="eng")return {};}return L"Tesseract English language data not found.";}catch(const std::exception& e){std::string m=e.what();return std::wstring(m.begin(),m.end());}}
std::wstring ExtractPreview(const OcrConfig& c,const fs::path& video,const fs::path& output,bool enhanced){try{TempFiles tmp;std::vector<std::wstring> args={L"-hide_banner",L"-loglevel",L"error",L"-nostdin",L"-y",L"-i",video.wstring()};if(enhanced){args.push_back(L"-vf");args.push_back(Filter(c));}args.insert(args.end(),{L"-frames:v",L"1",L"-pix_fmt",L"bgr24",output.wstring()});Run(c.ffmpeg,args,tmp.text);return {};}catch(const std::exception& e){std::string m=e.what();return std::wstring(m.begin(),m.end());}}
OcrResult ReadTimestamp(const fs::path& video){return ReadTimestamp(video,config);}
OcrResult ReadTimestamp(const fs::path& video,const OcrConfig& c) {
    try {
        TempFiles tmp;
        Run(c.ffmpeg, {L"-hide_banner", L"-loglevel", L"error", L"-nostdin", L"-y", L"-i", video.wstring(), L"-vf", Filter(c), L"-frames:v", L"1", tmp.image.wstring()}, tmp.text);
        Run(c.tesseract, {tmp.image.wstring(), L"stdout", L"-l", L"eng", L"--psm", L"7", L"-c", L"tessedit_char_whitelist=0123456789/: "}, tmp.text);
        std::ifstream f(tmp.text, std::ios::binary);
        std::string raw((std::istreambuf_iterator<char>(f)), {});
        static const std::regex pattern(R"(^\s*([0-9]{4})/([0-9]{2})/([0-9]{2})\s*([0-9]{2})\s*:\s*([0-9]{2})\s*:\s*([0-9]{2})\s*$)");
        std::smatch m;
        if (!std::regex_match(raw, m, pattern)) throw std::runtime_error("Unrecognized OCR timestamp: " + raw);
        using namespace std::chrono;
        auto num = [&](int i) { return std::stoi(m[i].str()); };
        year_month_day date{year{num(1)}, month{static_cast<unsigned>(num(2))}, day{static_cast<unsigned>(num(3))}};
        if (!date.ok() || num(1) < 1 || num(4) > 23 || num(5) > 59 || num(6) > 59) throw std::runtime_error("Invalid calendar date or time");
        std::string stamp = m[1].str()+"/"+m[2].str()+"/"+m[3].str()+" "+m[4].str()+":"+m[5].str()+":"+m[6].str();
        std::string name = m[1].str()+"-"+m[2].str()+"-"+m[3].str()+"_"+m[4].str()+"-"+m[5].str()+"-"+m[6].str()+".mp4";
        return {std::wstring(stamp.begin(),stamp.end()),std::wstring(name.begin(),name.end()),{}};
    } catch (const std::exception& e) {
        std::string msg = e.what(); return {{},{},std::wstring(msg.begin(),msg.end())};
    }
}
}
