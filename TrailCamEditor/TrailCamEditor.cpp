// TrailCam Editor 1.0.6.0 - direct video compilation from approved editing plans. No source video writes.
#define WIN32_LEAN_AND_MEAN
#define NOMINMAX
#include <windows.h>
#include <commctrl.h>
#include <shobjidl.h>
#include <shlobj.h>
#include <shlwapi.h>
#pragma comment(lib,"shlwapi.lib")
#include <shellapi.h>
#include <wrl/client.h>
#include <algorithm>
#include <cstdint>
#include <cstddef>
#include <filesystem>
#include <string>
#include <vector>
#include <cwchar>
#include <exception>
#include <thread>
#include <atomic>
#include <mutex>
#include <fstream>
#include <sstream>
#include <iterator>
#include <stdexcept>
#include <cmath>
#include <utility>
#include <iomanip>
#include <locale>
#include <map>
#include <limits>
#include <chrono>
#include "ThemeManager.h"
#include "EditorMenus.h"
namespace theme=trailcam::ui;
#pragma comment(lib,"ole32.lib")
#pragma comment(lib,"shell32.lib")
#pragma comment(lib,"uuid.lib")
#pragma comment(lib,"comctl32.lib")
#pragma comment(lib,"advapi32.lib")
#pragma comment(linker,"/manifestdependency:\"type='win32' name='Microsoft.Windows.Common-Controls' version='6.0.0.0' processorArchitecture='*' publicKeyToken='6595b64144ccf1df' language='*'\"")
using Microsoft::WRL::ComPtr;
namespace fs=std::filesystem;
using Ms=std::int64_t;
static constexpr wchar_t REG[]=L"Software\\TrailCamEditor";
static std::wstring ReadPref(const wchar_t* name){ wchar_t buf[32768]{}; DWORD n=sizeof(buf); return RegGetValueW(HKEY_CURRENT_USER,REG,name,RRF_RT_REG_SZ,nullptr,buf,&n)==ERROR_SUCCESS?buf:L""; }
static void SavePref(const wchar_t* name,const std::wstring& value){ HKEY k{}; if(RegCreateKeyExW(HKEY_CURRENT_USER,REG,0,nullptr,0,KEY_SET_VALUE,nullptr,&k,nullptr)==ERROR_SUCCESS){RegSetValueExW(k,name,0,REG_SZ,reinterpret_cast<const BYTE*>(value.c_str()),DWORD((value.size()+1)*sizeof(wchar_t))); RegCloseKey(k);} }
// Windows-defined folders avoid assumptions about drive letters or redirected user folders.
static std::wstring KnownFolder(REFKNOWNFOLDERID id){
 PWSTR raw=nullptr;HRESULT hr=SHGetKnownFolderPath(id,0,nullptr,&raw);
 std::wstring result;if(SUCCEEDED(hr)&&raw)result=raw;CoTaskMemFree(raw);return result;
}
static bool HasFFmpegPair(const fs::path& dir){
 if(dir.empty()||!dir.is_absolute())return false;
 std::error_code ec;return fs::is_regular_file(dir/L"ffmpeg.exe",ec)&&fs::is_regular_file(dir/L"ffprobe.exe",ec);
}
// Prefer the saved directory, then search the explicit PATH for a complete pair.
// A user can still choose any other installation using FFmpeg folder.
static std::wstring DiscoverFFmpeg(const std::wstring& saved){
 if(HasFFmpegPair(saved))return saved;
 wchar_t path[32768]{};DWORD n=GetEnvironmentVariableW(L"PATH",path,DWORD(std::size(path)));
 if(n&&n<std::size(path)){
  std::wistringstream entries(path);std::wstring entry;
  while(std::getline(entries,entry,L';')){
   if(entry.size()>=2&&entry.front()==L'"'&&entry.back()==L'"')entry=entry.substr(1,entry.size()-2);
   if(HasFFmpegPair(entry))return entry;
  }
 }
 return saved; // Retain an unavailable saved location for the manual folder picker.
}
static std::wstring Name(const std::wstring& p){return fs::path(p).filename().wstring();}
static std::string Utf8(const std::wstring& p){ int n=WideCharToMultiByte(CP_UTF8,WC_ERR_INVALID_CHARS,p.data(),int(p.size()),nullptr,0,nullptr,nullptr); if(n<=0)return {}; std::string s(n,'\0'); WideCharToMultiByte(CP_UTF8,WC_ERR_INVALID_CHARS,p.data(),int(p.size()),s.data(),n,nullptr,nullptr); return s; }
static std::wstring Time(Ms v){ v=std::max<Ms>(0,v); wchar_t b[64]{}; swprintf_s(b, L"%lld:%02lld.%03lld",static_cast<long long>(v/60000),static_cast<long long>((v/1000)%60),static_cast<long long>(v%1000)); return b; }
static bool LessPath(const std::wstring&a,const std::wstring&b){int natural=StrCmpLogicalW(Name(a).c_str(),Name(b).c_str());if(natural)return natural<0;int n=CompareStringOrdinal(Name(a).c_str(),-1,Name(b).c_str(),-1,TRUE); if(n==CSTR_EQUAL)n=CompareStringOrdinal(a.c_str(),-1,b.c_str(),-1,TRUE);return n==CSTR_LESS_THAN;}
static bool SamePath(const std::wstring&a,const std::wstring&b){return CompareStringOrdinal(a.c_str(),-1,b.c_str(),-1,TRUE)==CSTR_EQUAL;}
// VLC 3.x ABI, dynamically resolved; no VLC import libraries or headers needed.
struct Vlc {
 HMODULE dll{}; void* instance{}; void* player{};
 #define API(ret,name,...) using name##_t=ret(__cdecl*)(__VA_ARGS__); name##_t name{};
 API(const char*,libvlc_get_version,void)
 API(void*,libvlc_new,int,const char* const*)
 API(void,libvlc_release,void*)
 API(void*,libvlc_media_player_new,void*)
 API(void,libvlc_media_player_release,void*)
 API(void*,libvlc_media_new_path,void*,const char*)
 API(void,libvlc_media_release,void*)
 API(void,libvlc_media_player_set_media,void*,void*)
 API(void,libvlc_media_player_set_hwnd,void*,void*)
 API(int,libvlc_media_player_play,void*)
 API(void,libvlc_media_player_stop,void*)
 API(void,libvlc_media_player_set_pause,void*,int)
 API(int,libvlc_media_player_get_state,void*)
 API(Ms,libvlc_media_player_get_length,void*)
 API(Ms,libvlc_media_player_get_time,void*)
 API(void,libvlc_media_player_set_time,void*,Ms)
 API(int,libvlc_media_player_is_seekable,void*)
 API(unsigned,libvlc_media_player_has_vout,void*)
 API(void,libvlc_video_set_mouse_input,void*,unsigned)
 API(void,libvlc_video_set_key_input,void*,unsigned)
 API(void,libvlc_audio_set_mute,void*,int)
 API(float,libvlc_media_player_get_fps,void*)
 #undef API
 void Close(){ if(player){libvlc_media_player_stop(player);libvlc_media_player_release(player);player=nullptr;} if(instance){libvlc_release(instance);instance=nullptr;} if(dll){FreeLibrary(dll);dll=nullptr;} }
 bool Open(const std::wstring& dir,HWND video,std::wstring& error){
  Close(); auto path=(fs::path(dir)/L"libvlc.dll").wstring();
  if(!fs::is_directory(fs::path(dir)/L"plugins")){error=L"VLC plugins folder not found: "+dir;return false;}
  dll=LoadLibraryExW(path.c_str(),nullptr,LOAD_LIBRARY_SEARCH_DLL_LOAD_DIR|LOAD_LIBRARY_SEARCH_DEFAULT_DIRS);
  if(!dll){error=L"Cannot load 64-bit libvlc.dll (Windows error "+std::to_wstring(GetLastError())+L").";return false;}
  // Resolve version first to avoid calling the incompatible VLC 4 API.
  libvlc_get_version=reinterpret_cast<libvlc_get_version_t>(GetProcAddress(dll,"libvlc_get_version"));
  if(!libvlc_get_version||!libvlc_get_version()||libvlc_get_version()[0]!='3'||libvlc_get_version()[1]!='.'){error=L"TrailCam Editor requires 64-bit VLC 3.x.";Close();return false;}
  #undef LOAD
  #define LOAD(name) name=reinterpret_cast<name##_t>(GetProcAddress(dll,#name)); if(!name){error=L"Missing required VLC 3.x export.";Close();return false;}
  LOAD(libvlc_new) LOAD(libvlc_release) LOAD(libvlc_media_player_new) LOAD(libvlc_media_player_release)
  LOAD(libvlc_media_new_path) LOAD(libvlc_media_release) LOAD(libvlc_media_player_set_media) LOAD(libvlc_media_player_set_hwnd)
  LOAD(libvlc_media_player_play) LOAD(libvlc_media_player_stop) LOAD(libvlc_media_player_set_pause) LOAD(libvlc_media_player_get_state)
  LOAD(libvlc_media_player_get_length) LOAD(libvlc_media_player_get_time) LOAD(libvlc_media_player_set_time)
  LOAD(libvlc_media_player_is_seekable) LOAD(libvlc_media_player_has_vout) LOAD(libvlc_video_set_mouse_input) LOAD(libvlc_video_set_key_input) LOAD(libvlc_audio_set_mute)
  #undef LOAD
  libvlc_media_player_get_fps=reinterpret_cast<libvlc_media_player_get_fps_t>(GetProcAddress(dll,"libvlc_media_player_get_fps"));
  auto plugins=(fs::path(dir)/L"plugins").wstring(); SetEnvironmentVariableW(L"VLC_PLUGIN_PATH",plugins.c_str());
  const char* args[]={"--no-video-title-show","--no-osd","--avcodec-hw=any"};
  instance=libvlc_new(int(sizeof(args)/sizeof(args[0])),args); if(!instance){error=L"VLC initialization failed.";Close();return false;}
  player=libvlc_media_player_new(instance); if(!player){error=L"VLC player creation failed.";Close();return false;}
  libvlc_media_player_set_hwnd(player,video); libvlc_video_set_mouse_input(player,0);libvlc_video_set_key_input(player,0);return true;
 }
 bool Load(const std::wstring& path){ if(!player)return false; libvlc_media_player_stop(player); auto s=Utf8(path); if(s.empty())return false;auto m=libvlc_media_new_path(instance,s.c_str()); if(!m)return false;libvlc_media_player_set_media(player,m);libvlc_media_release(m);return libvlc_media_player_play(player)==0; }
};
// Pure editing model; all times are integer milliseconds.
struct Interval { Ms a,b; };
struct EditPlan {
 Ms length=0, buffer=2000, arrival=-1, departure=-1;
 std::vector<Interval> gaps; int active=-1; Ms pending=-1;
 enum class State { Pending, Approved, Excluded }; State state=State::Pending;
 bool touched=false;
 std::vector<Interval> Segments() const {
  Ms a=arrival<0?0:std::max<Ms>(0,arrival-buffer), b=departure<0?length:std::min(length,departure+buffer);
  if(b<=a)return {};
  std::vector<Interval> removed;
  for(auto g:gaps){Ms x=std::max(a,g.a+buffer), y=std::min(b,g.b-buffer);if(y>x)removed.push_back({x,y});}
  std::sort(removed.begin(),removed.end(),[](auto x,auto y){return x.a<y.a;});
  std::vector<Interval> result;Ms cursor=a;
  for(auto g:removed){if(g.a>cursor)result.push_back({cursor,g.a});cursor=std::max(cursor,g.b);}
  if(cursor<b)result.push_back({cursor,b});return result;
 }
 bool Full()const{auto s=Segments();return s.size()==1&&s[0].a==0&&s[0].b==length;}
 Ms Kept()const{Ms n=0;for(auto s:Segments())n+=s.b-s.a;return n;}
 void Changed(){state=State::Pending;touched=true;}
 bool MarkArrival(Ms t){if(t<0||t>length)return false;auto old=arrival;arrival=t;if(Segments().empty()){arrival=old;return false;}Changed();return true;}
 bool MarkDeparture(Ms t){if(t<0||t>length)return false;auto old=departure;departure=t;if(Segments().empty()){departure=old;return false;}Changed();return true;}
 bool GapStart(Ms t){if(t<0||t>length)return false;if(active>=0){auto& g=gaps[active];if(t>=g.b)return false;auto old=g.a;g.a=t;if(Segments().empty()){g.a=old;return false;}}else pending=t;Changed();return true;}
 bool GapEnd(Ms t){if(t<0||t>length)return false;if(active>=0){auto& g=gaps[active];if(t<=g.a)return false;auto old=g.b;g.b=t;if(Segments().empty()){g.b=old;return false;}}else{if(pending<0||t<=pending)return false;gaps.push_back({pending,t});if(Segments().empty()){gaps.pop_back();return false;}active=int(gaps.size())-1;pending=-1;}Changed();return true;}
 void NewGap(){active=-1;pending=-1;Changed();}
 void Reset(){arrival=departure=pending=-1;active=-1;gaps.clear();Changed();}
 bool SetBuffer(Ms n){auto old=buffer;buffer=n;if(Segments().empty()){buffer=old;return false;}Changed();return true;}
};

// Last user-selected buffer is a default, not a retroactive change to saved edits.
static Ms ParseGapBufferPreference(const std::wstring& value){
 if(value.size()==1&&value[0]>=L'0'&&value[0]<=L'5')return Ms(value[0]-L'0')*1000;
 return 2000;
}
static Ms defaultGapBuffer=2000;
static bool ApplyDefaultGapBuffer(EditPlan& p,Ms value){
 if(p.state!=EditPlan::State::Pending||p.touched||p.arrival>=0||p.departure>=0||p.pending>=0||!p.gaps.empty()||p.active>=0||p.buffer==value)return false;
 p.buffer=value;return true;
}
static EditPlan NewDefaultPlan(){EditPlan p;p.buffer=defaultGapBuffer;return p;}

// Preserve explicit edits when shortening a container-length plan to real video.
static Ms LastExplicitMarker(const EditPlan& p){
 Ms last=std::max({p.arrival,p.departure,p.pending});for(auto g:p.gaps)last=std::max(last,g.b);return last;
}
static bool ConstrainPlan(EditPlan& p,Ms limit){
 if(limit<=0||limit>=p.length||LastExplicitMarker(p)>limit)return false;
 for(auto x:p.Segments())if(x.a>=limit)return false; // do not silently drop an entire retained segment
 auto candidate=p;candidate.length=limit;if(candidate.Segments().empty())return false;
 p=std::move(candidate);return true; // retain review state, markers, buffers, gaps
}
#include "QueueOrder.h"
static ordering::Mode queueMode=ordering::Mode::Name;
#include "EditHistory.h"
static edits::History editHistory;
static HWND orderButtons[5]{};
static int dropLine=-1;
static void OrderQueue(int command,int slot=-1);
static HWND historyUndoBtn{},historyRedoBtn{};
static Vlc vlc;
static bool ffFound=false;
enum {ID_FILES=101,ID_OUT,ID_VLC,ID_QUEUE,ID_PREV,ID_NEXT,ID_PLAY,ID_BACK,ID_FORWARD,ID_MUTE,ID_TIMELINE,ID_VLC_STATUS,ID_ARRIVE,ID_DEPART,ID_GAPSTART,ID_GAPEND,ID_NEWGAP,ID_RESET,ID_ACCEPT,ID_EXCLUDE,ID_UNDO,ID_BUFFER,ID_GAPSELECT,ID_FFMPEG,ID_FF_STATUS,ID_WORKERS,ID_ENCODER,ID_FINALIZE,ID_CANCEL,ID_REMOVEGAP,ID_QUALITY,ID_CUSTOMRATE,ID_SESSION_NEW,ID_SESSION_OPEN,ID_SESSION_SAVE,ID_SESSION_SAVEAS,ID_SESSION_REPORT,ID_SESSION_EXIT,ID_STATS,ID_CSV,ID_HISTORY,ID_ABOUT,ID_OPENOUTPUT,ID_KEYS,ID_FRAMEBACK,ID_FRAMEFORWARD,ID_QUEUE_ADD,ID_QUEUE_REMOVE,ID_COMPILE,ID_COMPILE_REPORT,ID_COMPILE_LOGS,ID_COMPILE_HISTORY,ID_EDIT_UNDO,ID_EDIT_REDO,ID_ORDER_NAME,ID_ORDER_DATE,ID_ORDER_MANUAL,ID_ORDER_UP,ID_ORDER_DOWN,ID_RECENT_FIRST=2000};
static HWND mainWnd{},video{},queue{},timeline{},filesBtn{},outBtn{},vlcBtn{},vlcStatus{},prevBtn{},nextBtn{},playBtn{},backBtn{},fwdBtn{},muteBtn{},sourceLabel{},outLabel{},clipLabel{},clockLabel{},statusLabel{},queueLabel{};
static HWND arriveBtn{},departBtn{},gapStartBtn{},gapEndBtn{},newGapBtn{},resetBtn{},acceptBtn{},excludeBtn{},undoBtn{},bufferBox{},bufferLabel{},planLabel{},gapBox{},gapLabel{};
static std::vector<EditPlan> plans;
static HINSTANCE inst{}; static HFONT font{}; static HWND tooltips{}; static int tipsRegistered=0; static constexpr int EXPECTED_TIPS=50;
static std::vector<std::wstring> paths; static int current=-1; static std::wstring output,sourceDir,vlcDir;
static Ms duration=0,position=0,wanted=0,restartSeek=-1; static bool opening=false,dragging=false,pendingSeek=false,muted=false,restorePlaying=false,seekable=false,initialPause=false;
static ULONGLONG openedAt=0,lastSeekAt=0; static bool haveClip=false,clipVideoLimited=false;
// During scrubbing keep the decoder running silently. Only the newest target is sent.
// A single paused seek after settling corrects playback drift at mouse release.
enum class ScrubPhase { Idle, Live, Pausing, Final };
static ScrubPhase scrub=ScrubPhase::Idle;
static ULONGLONG scrubPhaseAt=0;
static constexpr ULONGLONG SEEK_INTERVAL=65, LIVE_SETTLE=100, PAUSE_TIMEOUT=600, FINAL_SETTLE=350;
static void ResetScrub(){scrub=ScrubPhase::Idle;pendingSeek=false;dragging=false;restorePlaying=false;lastSeekAt=0;scrubPhaseAt=0;}
static void ApplyMute(){if(vlc.player)vlc.libvlc_audio_set_mute(vlc.player,(muted||opening||scrub!=ScrubPhase::Idle)?1:0);}

static void Text(HWND h,const std::wstring&s){SetWindowTextW(h,s.c_str());}
static void Status(const std::wstring&s){Text(statusLabel,s);}
static void RefreshVlcStatus(){
 if(!vlcStatus)return;
 Text(vlcStatus,vlc.player?L"VLC ready":L"VLC not found or not initialized");
 InvalidateRect(vlcStatus,nullptr,TRUE);
}
static void DrawVlcStatus(const DRAWITEMSTRUCT& d){
 RECT r=d.rcItem; HDC dc=d.hDC; FillRect(dc,&r,theme::Dark()?theme::GetBrushes().bg:GetSysColorBrush(COLOR_BTNFACE));
 const bool ready=d.CtlID==ID_FF_STATUS?ffFound:vlc.player!=nullptr;
 const int x=(r.left+r.right)/2,y=(r.top+r.bottom)/2;
 // Use drawn strokes rather than a font-dependent check-mark glyph.
 if(ready){HPEN p=CreatePen(PS_SOLID,3,theme::Dark()?RGB(108,222,153):RGB(24,132,63));HGDIOBJ old=SelectObject(dc,p);
  MoveToEx(dc,x-7,y,nullptr);LineTo(dc,x-2,y+5);LineTo(dc,x+8,y-7);
  SelectObject(dc,old);DeleteObject(p);
 }else{SetBkMode(dc,TRANSPARENT);SetTextColor(dc,theme::Dark()?RGB(255,205,100):RGB(156,108,0));
  HFONT f=CreateFontW(-20,0,0,0,FW_BOLD,FALSE,FALSE,FALSE,DEFAULT_CHARSET,OUT_DEFAULT_PRECIS,CLIP_DEFAULT_PRECIS,DEFAULT_QUALITY,DEFAULT_PITCH,L"Segoe UI");
  HGDIOBJ old=f?SelectObject(dc,f):nullptr;DrawTextW(dc,L"?",1,&r,DT_CENTER|DT_VCENTER|DT_SINGLELINE|DT_NOPREFIX);
  if(old)SelectObject(dc,old);if(f)DeleteObject(f);
 }
}
static HWND Make(const wchar_t* cls,const wchar_t* text,DWORD style,int id=0,DWORD ex=0){HWND h=CreateWindowExW(ex,cls,text,theme::ControlStyle(cls,style)|WS_CHILD|WS_VISIBLE|WS_CLIPSIBLINGS,0,0,10,10,mainWnd,reinterpret_cast<HMENU>(static_cast<INT_PTR>(id)),inst,nullptr);if(h&&font)SendMessageW(h,WM_SETFONT,reinterpret_cast<WPARAM>(font),TRUE);return h;}
// Rendering uses an immutable snapshot of the approved plans. No source writes.
struct OrdinalLess {bool operator()(const std::wstring& a,const std::wstring& b)const{return CompareStringOrdinal(a.c_str(),-1,b.c_str(),-1,TRUE)==CSTR_LESS_THAN;}};
struct Fingerprint {
 uint64_t size=0, stamp=0;
 bool valid=false;
 // UI-thread metadata travels with the source through permutations and removals.
 // The session wire format and identity check still use only size and last-write time.
 bool usedModified=false;
 uint64_t calendarStamp=0;
};
static Fingerprint Finger(const std::wstring& path){WIN32_FILE_ATTRIBUTE_DATA d{};if(!GetFileAttributesExW(path.c_str(),GetFileExInfoStandard,&d)||(d.dwFileAttributes&FILE_ATTRIBUTE_DIRECTORY))return {};return {(uint64_t(d.nFileSizeHigh)<<32)|d.nFileSizeLow,(uint64_t(d.ftLastWriteTime.dwHighDateTime)<<32)|d.ftLastWriteTime.dwLowDateTime,true};}
static bool EqualFinger(Fingerprint a,Fingerprint b){return a.valid&&b.valid&&a.size==b.size&&a.stamp==b.stamp;}
static std::vector<Fingerprint> fingerprints;
static HWND sessionNewBtn{},sessionOpenBtn{},sessionSaveBtn{};
static HMENU fileMenu{},recentMenu{};
static HWND statsBtn{},statsLabel{},openOutputBtn{},frameBackBtn{},frameForwardBtn{},queueAddBtn{},queueRemoveBtn{};
static std::vector<std::wstring> recentPaths;
static std::vector<bool> previouslyFinalized;
static size_t historyReadErrors=0;
static Ms reviewMs=0,lastRenderMs=0;
static uint64_t lastOutputBytes=0;
static bool lastOutputKnown=false;
static ULONGLONG reviewTick=0;
static std::wstring sessionPath,lastRenderReport;
static Fingerprint sessionFileFinger;
static bool sessionDirty=false,loadingSession=false;
static void UpdateSessionTitle(){Text(mainWnd,L"TrailCam Editor 1.0.6.0 - "+(sessionPath.empty()?std::wstring(L"Untitled session"):Name(sessionPath))+(sessionDirty?L" *":L""));}
static void MarkSessionDirty(){if(!paths.empty()&&!loadingSession&&!sessionDirty){sessionDirty=true;UpdateSessionTitle();}}
static bool ConfirmDiscard();
static HANDLE recoveryLock=nullptr;
static std::wstring recoveryPath, startupProject;
static std::string recoveryBytes;
static bool recoveryEnabled=false, recoveryPrompt=false;
static void ClearRecovery(){if(!recoveryEnabled||recoveryPath.empty())return;if(!DeleteFileW(recoveryPath.c_str())&&GetLastError()!=ERROR_FILE_NOT_FOUND){recoveryEnabled=false;Status(L"Recovery snapshot could not be removed; check Recovery folder.");return;}recoveryBytes.clear();}
// Task Dialog custom labels; older common-controls installations fall back to MessageBox.
static int LabeledChoice(const wchar_t* caption,const wchar_t* text,const wchar_t* yes,const wchar_t* no){
 auto result=theme::ShowDarkPrompt(mainWnd,inst,0,caption,text,MB_YESNOCANCEL|MB_ICONWARNING,yes,no);
 if(result==IDYES||result==IDNO||result==IDCANCEL)return static_cast<int>(result);
 HMODULE dll=GetModuleHandleW(L"comctl32.dll");using Fn=HRESULT(WINAPI*)(const TASKDIALOGCONFIG*,int*,int*,BOOL*);auto fn=dll?reinterpret_cast<Fn>(GetProcAddress(dll,"TaskDialogIndirect")):nullptr;
 if(fn){TASKDIALOG_BUTTON buttons[]={{IDYES,yes},{IDNO,no},{IDCANCEL,L"Cancel"}};TASKDIALOGCONFIG cfg{};cfg.cbSize=sizeof(cfg);cfg.hwndParent=mainWnd;cfg.dwFlags=TDF_ALLOW_DIALOG_CANCELLATION;cfg.pszWindowTitle=caption;cfg.pszMainInstruction=text;cfg.pszMainIcon=TD_WARNING_ICON;cfg.cButtons=3;cfg.pButtons=buttons;cfg.nDefaultButton=IDYES;int choice=IDCANCEL;if(SUCCEEDED(fn(&cfg,&choice,nullptr,nullptr)))return choice;}
 return theme::Message(mainWnd,text,caption,MB_YESNOCANCEL|MB_ICONQUESTION|MB_DEFBUTTON1);
}
static void SaveWindowPlacement(){WINDOWPLACEMENT p{};p.length=sizeof(p);if(!GetWindowPlacement(mainWnd,&p))return;auto r=p.rcNormalPosition;SavePref(L"WindowPlacement",std::to_wstring(r.left)+L" "+std::to_wstring(r.top)+L" "+std::to_wstring(r.right)+L" "+std::to_wstring(r.bottom)+L" "+std::to_wstring(IsZoomed(mainWnd)||(IsIconic(mainWnd)&&(p.flags&WPF_RESTORETOMAXIMIZED))?1:0));}
static bool RestoreWindowPlacement(HWND h){std::wistringstream in(ReadPref(L"WindowPlacement"));RECT r{};int maxed=0;if(!(in>>r.left>>r.top>>r.right>>r.bottom>>maxed)||r.left<-100000||r.left>100000||r.top<-100000||r.top>100000||r.right<-100000||r.right>100000||r.bottom<-100000||r.bottom>100000||r.right-r.left<1060||r.bottom-r.top<740||r.right-r.left>16000||r.bottom-r.top>16000||(maxed!=0&&maxed!=1))return false;WINDOWPLACEMENT p{};p.length=sizeof(p);if(!GetWindowPlacement(h,&p))return false; // Window-placement coordinates are workspace coordinates.
 HMONITOR mon=MonitorFromRect(&r,MONITOR_DEFAULTTONULL);if(!mon)return false;MONITORINFO info{};info.cbSize=sizeof(info);if(!GetMonitorInfoW(mon,&info))return false;RECT visible{};if(!IntersectRect(&visible,&r,&info.rcWork)||visible.right-visible.left<160||visible.bottom-visible.top<100)return false;
 p.rcNormalPosition=r;p.flags=0;p.showCmd=SW_SHOWNORMAL;SetWindowPlacement(h,&p);return maxed!=0;
}

struct RenderJob {std::wstring source,name;Fingerprint fingerprint;Ms start=0,end=0;bool copy=false;};
struct RenderSpec {std::wstring dest,ffmpeg,ffprobe;std::vector<RenderJob> jobs;std::vector<std::pair<std::wstring,Fingerprint>> sources;bool gpu=true;int workers=2;int quality=0;int64_t customRate=6000000;size_t excluded=0;};
// Windows command line quoting: preserve backslashes before a quote or closing quote.
static std::wstring QuoteArg(const std::wstring& s){std::wstring out=L"\"";size_t slash=0;for(wchar_t ch:s){if(ch==L'\\'){++slash;continue;}if(ch==L'\"'){out.append(slash*2+1,L'\\');out+=ch;}else{out.append(slash,L'\\');out+=ch;}slash=0;}out.append(slash*2,L'\\');return out+L'\"';}
static std::wstring Seconds(Ms t){return std::to_wstring(t/1000)+L"."+std::to_wstring(1000+t%1000).substr(1);}
// A bitrate is an average target, not a promise about final size or instantaneous rate.
static constexpr int64_t QualityRates[]={0,4000000,6000000,8000000,10000000,12000000};
static constexpr int CUSTOM_QUALITY=int(std::size(QualityRates));
// Decimal Mbps, up to three fractional digits. No locale-dependent parsing or rounding.
static int64_t ParseCustomMbps(const std::wstring& text){
 if(text.empty()||text.size()>7)return 0;
 int64_t whole=0,frac=0,scale=1;bool dot=false,haveWhole=false;int digits=0;
 for(wchar_t c:text){if(c==L'.'&&!dot&&haveWhole){dot=true;continue;}if(c<L'0'||c>L'9')return 0;
  if(!dot){haveWhole=true;whole=whole*10+(c-L'0');if(whole>100)return 0;}
  else{if(++digits>3)return 0;frac=frac*10+(c-L'0');scale*=10;}}
 if(!haveWhole||(dot&&digits==0))return 0;
 auto rate=whole*1000000+frac*(1000000/scale);return rate>=100000&&rate<=100000000?rate:0;
}
// Versioned UTF-8 project format. Quoted fields use std::quoted escaping.
// The parser is deliberately bounded and transactional; no UI state is modified here.
struct SessionData {
 int sourceFormat=0; // Read from disk for upgrade handling only.
 ordering::Mode mode=ordering::Mode::Name;
 std::vector<std::wstring> files;
 std::vector<Fingerprint> fingers;
 std::vector<EditPlan> edits;
 std::wstring destination,custom=L"6",lastRender;
 int selected=0,encoder=0,workers=1,quality=0;
 Ms playhead=0;bool mute=false,completed=false;
 Ms reviewMs=0,renderMs=0;uint64_t outputBytes=0;bool outputKnown=false;
};
static constexpr size_t MAX_PROJECT_BYTES=32*1024*1024, MAX_PROJECT_CLIPS=20000, MAX_PROJECT_GAPS=1000;
static void ProjectCheck(bool ok){if(!ok)throw std::runtime_error("Invalid or unsupported TCE session file");}
static void ValidateEdit(const EditPlan& p){
 ProjectCheck(p.length>=0&&p.length<=86400000LL&&p.buffer>=0&&p.buffer<=5000&&p.buffer%1000==0);
 auto marker=[&](Ms t){return t>=-1&&t<=p.length;};
 ProjectCheck(marker(p.arrival)&&marker(p.departure)&&marker(p.pending));
 ProjectCheck(p.gaps.size()<=MAX_PROJECT_GAPS&&p.active>=-1&&p.active<int(p.gaps.size())&&(p.active<0||p.pending<0));
 for(auto g:p.gaps)ProjectCheck(g.a>=0&&g.a<g.b&&g.b<=p.length);
 ProjectCheck(int(p.state)>=0&&int(p.state)<=2);
 if(!p.length)ProjectCheck(p.state==EditPlan::State::Pending&&p.arrival==-1&&p.departure==-1&&p.pending==-1&&p.gaps.empty());
 else ProjectCheck(!p.Segments().empty());
 if(p.state==EditPlan::State::Approved)ProjectCheck(p.pending<0);
}
static void ValidateSession(const SessionData& s){
 ProjectCheck(s.reviewMs>=0&&s.renderMs>=0&&s.reviewMs<=315360000000LL&&s.renderMs<=315360000000LL);
 size_t n=s.files.size();ProjectCheck(n>0&&n<=MAX_PROJECT_CLIPS&&s.fingers.size()==n&&s.edits.size()==n);
 ProjectCheck(s.selected>=0&&s.selected<int(n)&&s.playhead>=0&&s.playhead<=s.edits[s.selected].length);
 ProjectCheck(s.encoder>=0&&s.encoder<=1&&s.workers>=0&&s.workers<=2&&s.quality>=0&&s.quality<=CUSTOM_QUALITY&&ParseCustomMbps(s.custom)>0);
 ProjectCheck(s.destination.size()<32768&&s.destination.find(L'\0')==std::wstring::npos&&s.lastRender.size()<65536);
 for(size_t i=0;i<n;++i){ProjectCheck(!s.files[i].empty()&&s.files[i].size()<32768&&s.files[i].find(L'\0')==std::wstring::npos&&s.fingers[i].valid);ValidateEdit(s.edits[i]);if(s.completed)ProjectCheck(s.edits[i].state!=EditPlan::State::Pending);}
}
static std::wstring EncodeSession(const SessionData& s,int minimumFormat=2){
 ValidateSession(s);std::wostringstream o;o.imbue(std::locale::classic());
 const int format=std::max(minimumFormat,ordering::Format(s.mode));
 ProjectCheck(format>=2&&format<=4);
 o<<L"TCE_SESSION "<<format<<L'\n';
 if(format>=3)o<<int(s.mode)<<L'\n';
 o<<std::quoted(s.destination)<<L'\n'<<s.selected<<L' '<<s.playhead<<L' '<<int(s.mute)<<L' '<<s.encoder<<L' '<<s.workers<<L' '<<s.quality<<L' '<<int(s.completed)<<L'\n'<<std::quoted(s.custom)<<L'\n'<<std::quoted(s.lastRender)<<L'\n'<<s.reviewMs<<L' '<<s.renderMs<<L' '<<s.outputBytes<<L' '<<int(s.outputKnown)<<L'\n'<<s.files.size()<<L'\n';
 for(size_t i=0;i<s.files.size();++i){auto& p=s.edits[i];auto f=s.fingers[i];o<<std::quoted(s.files[i])<<L'\n'<<f.size<<L' '<<f.stamp<<L'\n'<<p.length<<L' '<<p.buffer<<L' '<<p.arrival<<L' '<<p.departure<<L' '<<p.active<<L' '<<p.pending<<L' '<<int(p.state)<<L' '<<int(p.touched)<<L' '<<p.gaps.size()<<L'\n';for(auto g:p.gaps)o<<g.a<<L' '<<g.b<<L'\n';}
 o<<L"END\n";return o.str();
}
static SessionData DecodeSession(const std::wstring& text){
 ProjectCheck(text.size()<=MAX_PROJECT_BYTES);std::wistringstream in(text);in.imbue(std::locale::classic());SessionData s;std::wstring magic,end;int version=0,mute=0,completed=0;long long n=0;
 auto quoted=[&](std::wstring& v){in>>std::ws;ProjectCheck(in.peek()==L'"');ProjectCheck(bool(in>>std::quoted(v)));};
 ProjectCheck(bool(in>>magic>>version)&&magic==L"TCE_SESSION"&&(version>=1&&version<=4));
 s.sourceFormat=version;
 if(version>=3){
  int mode=0;
  ProjectCheck(bool(in>>mode)&&mode>=0&&mode<=(version==3?2:4));
  s.mode=ordering::Mode(mode);
 }
 quoted(s.destination);
 ProjectCheck(bool(in>>s.selected>>s.playhead>>mute>>s.encoder>>s.workers>>s.quality>>completed)&&(mute==0||mute==1)&&(completed==0||completed==1));s.mute=mute!=0;s.completed=completed!=0;quoted(s.custom);quoted(s.lastRender);if(version>=2){int known=0;ProjectCheck(bool(in>>s.reviewMs>>s.renderMs>>s.outputBytes>>known)&&(known==0||known==1));s.outputKnown=known!=0;}
 ProjectCheck(bool(in>>n)&&n>0&&n<=static_cast<long long>(MAX_PROJECT_CLIPS));s.files.reserve(size_t(n));s.fingers.reserve(size_t(n));s.edits.reserve(size_t(n));
 for(long long i=0;i<n;++i){std::wstring path;quoted(path);Fingerprint f;EditPlan p;int state=0,touched=0;long long gaps=0;ProjectCheck(bool(in>>f.size>>f.stamp>>p.length>>p.buffer>>p.arrival>>p.departure>>p.active>>p.pending>>state>>touched>>gaps)&&state>=0&&state<=2&&(touched==0||touched==1)&&gaps>=0&&gaps<=static_cast<long long>(MAX_PROJECT_GAPS));f.valid=true;p.state=static_cast<EditPlan::State>(state);p.touched=touched!=0;for(long long j=0;j<gaps;++j){Interval g{};ProjectCheck(bool(in>>g.a>>g.b));p.gaps.push_back(g);}ValidateEdit(p);s.files.push_back(std::move(path));s.fingers.push_back(f);s.edits.push_back(std::move(p));}
 ProjectCheck(bool(in>>end)&&end==L"END");in>>std::ws;ProjectCheck(in.eof());ValidateSession(s);return s;
}

// Statistics are based on actual approved decisions, never on unreviewed footage.
struct BatchStats {size_t total=0,reviewed=0,full=0,edited=0,excluded=0,segments=0,known=0;Ms original=0,reviewedOriginal=0,kept=0;uint64_t bytes=0;};
static BatchStats CalculateStats(const std::vector<EditPlan>& edits,const std::vector<Fingerprint>& fingers){
 BatchStats a;a.total=edits.size();for(size_t i=0;i<edits.size();++i){const auto& p=edits[i];if(p.length>0){++a.known;a.original+=p.length;}if(i<fingers.size()&&fingers[i].valid)a.bytes+=fingers[i].size;if(p.state==EditPlan::State::Pending)continue;++a.reviewed;a.reviewedOriginal+=p.length;if(p.state==EditPlan::State::Excluded){++a.excluded;continue;}if(p.Full())++a.full;else ++a.edited;a.kept+=p.Kept();a.segments+=p.Segments().size();}return a;
}
static std::wstring CsvField(std::wstring v){if(!v.empty()&&(v[0]==L'='||v[0]==L'+'||v[0]==L'-'||v[0]==L'@'||v[0]==L'\t'||v[0]==L'\r'))v=L"'"+v;std::wstring r=L"\"";for(auto c:v){if(c==L'\"')r+=c;r+=c;}return r+L"\"";}
static std::wstring CsvRow(const std::vector<std::wstring>& fields){std::wstring row;for(size_t i=0;i<fields.size();++i){if(i)row+=L',';row+=CsvField(fields[i]);}return row+L"\r\n";}
static int64_t FixedRate(int choice,int64_t custom=0){return choice==CUSTOM_QUALITY?custom:choice>=0&&choice<CUSTOM_QUALITY?QualityRates[choice]:0;}
static int64_t TargetRate(int choice,int64_t sourceRate,int64_t custom=0){auto fixed=FixedRate(choice,custom);return fixed>0?fixed:sourceRate>0?sourceRate:6000000;}
static std::wstring RateText(int64_t rate){if(rate<=0)return L"unknown";wchar_t text[64]{};swprintf_s(text,L"%.2f Mbps",double(rate)/1000000.0);return text;}
static std::vector<std::wstring> EncodeArgs(const RenderJob& j,const std::wstring& dest,bool gpu,int64_t rate){
 std::vector<std::wstring> a={L"-hide_banner",L"-loglevel",L"error",L"-nostdin",L"-n",L"-ss",Seconds(j.start),L"-accurate_seek",L"-threads",L"2",L"-i",j.source,L"-t",Seconds(j.end-j.start),L"-map",L"0:v:0",L"-map",L"0:a:0?",L"-map_metadata",L"0",L"-map_chapters",L"-1",L"-c:v",gpu?L"h264_nvenc":L"libx264"};
 if(gpu)a.insert(a.end(),{L"-preset",L"p5",L"-tune",L"hq",L"-rc",L"vbr"});else a.insert(a.end(),{L"-preset",L"fast",L"-threads",L"4"});
 a.insert(a.end(),{L"-b:v",std::to_wstring(rate),L"-maxrate",std::to_wstring(rate+rate/3),L"-bufsize",std::to_wstring(rate*2)});
 a.insert(a.end(),{L"-pix_fmt",L"yuv420p",L"-fps_mode",L"vfr",L"-c:a",L"aac",L"-b:a",L"64k",L"-movflags",L"+faststart",dest});return a;
}
static std::vector<RenderJob> MakeJobs(const std::wstring& source,const EditPlan& p,Fingerprint fp){
 std::vector<RenderJob> result;if(p.state==EditPlan::State::Excluded)return result;
 if(p.state!=EditPlan::State::Approved||p.pending>=0||p.length<=0)throw std::runtime_error("Unapproved or invalid plan");auto seg=p.Segments();if(seg.empty())throw std::runtime_error("Empty approved plan");
 auto stem=fs::path(source).stem().wstring();for(size_t i=0;i<seg.size();++i){auto s=seg[i];if(s.a<0||s.b>p.length||s.b<=s.a)throw std::runtime_error("Invalid segment");std::wstring suffix;if(seg.size()>1){suffix=L"-seg";if(i+1<10)suffix+=L"0";suffix+=std::to_wstring(i+1);}else if(!p.Full())suffix=s.a==0?L"-early-departure":s.b==p.length?L"-late-arrival":L"-trimmed";result.push_back({source,p.Full()?Name(source):stem+suffix+L".mp4",fp,s.a,s.b,p.Full()});}return result;
}
static HWND compileBtn{};
static HWND ffBtn{},ffStatus{},workersBox{},encoderBox{},finalizeBtn{},cancelBtn{},renderBar{},removeGapBtn{},qualityBox{},customBox{},customLabel{};
static std::wstring ffDir;static bool rendering=false,finalized=false;
static std::thread renderThread;
static std::atomic_bool stopRender{false},renderFailed{false},renderDone{false},publishing{false};
static std::atomic_size_t stagedCount{0},publishedCount{0},copiedCount{0},gpuCount{0},cpuCount{0},fallbackCount{0};
static std::mutex renderMutex,spawnMutex;
static std::wstring renderDetail,renderResult;static size_t renderTotal=0;static ULONGLONG renderStarted=0;
static void Detail(const std::wstring& text){std::lock_guard<std::mutex> lock(renderMutex);renderDetail=text;}
static void FailRender(const std::wstring& text){std::lock_guard<std::mutex> lock(renderMutex);if(!renderFailed.load())renderResult=text;renderFailed=true;}
static bool Stopping(){return stopRender.load()||renderFailed.load();}
static std::string ReadBytes(const fs::path& p){std::ifstream f(p,std::ios::binary);return std::string(std::istreambuf_iterator<char>(f),{});}
static void WriteLog(const fs::path& p,const std::wstring& text){std::ofstream f(p,std::ios::binary|std::ios::app);f<<Utf8(text)<<"\r\n";if(!f)throw std::runtime_error("Cannot write render log");}
// FFmpeg reports key/value progress to a separate file. Read a bounded tail and
// require frame count or media time to advance, not just repeated heartbeats.
static bool ReadEncodeProgress(const fs::path& file,int64_t& frame,int64_t& mediaUs){
 std::ifstream in(file,std::ios::binary|std::ios::ate);if(!in)return false;auto end=in.tellg();if(end<=0)return false;
 auto bytes=std::min<std::streamoff>(static_cast<std::streamoff>(end),8192);in.seekg(-bytes,std::ios::end);std::string tail(static_cast<size_t>(bytes),'\0');in.read(tail.data(),bytes);tail.resize(static_cast<size_t>(in.gcount()));
 // Ignore partial first/last lines (a child process may be writing right now).
 if(static_cast<std::streamoff>(end)>bytes){auto first=tail.find('\n');if(first==std::string::npos)return false;tail.erase(0,first+1);}auto last=tail.rfind('\n');if(last==std::string::npos)return false;tail.resize(last+1);
 bool advanced=false;std::istringstream lines(tail);std::string line;while(std::getline(lines,line)){if(!line.empty()&&line.back()=='\r')line.pop_back();auto eq=line.find('=');if(eq==std::string::npos)continue;auto key=line.substr(0,eq);if(key!="frame"&&key!="out_time_us")continue;try{auto value=line.substr(eq+1);size_t used=0;auto n=std::stoll(value,&used);if(used!=value.size()||n<0)continue;auto& maxSeen=key=="frame"?frame:mediaUs;if(n>maxSeen){maxSeen=n;advanced=true;}}catch(...){}}
 return advanced;
}
static bool RunProcess(const std::wstring& exe,const std::vector<std::wstring>& args,const fs::path& log,DWORD timeout=300000,bool independent=false,const fs::path& progress={},bool* stalled=nullptr){
 if(!independent&&Stopping())return false;std::wstring cmd=QuoteArg(exe);for(auto& a:args)cmd+=L" "+QuoteArg(a);std::vector<wchar_t> buf(cmd.begin(),cmd.end());buf.push_back(0);PROCESS_INFORMATION pi{};
 { // Serialize inheritable handle creation so parallel child processes cannot inherit each other's logs.
  std::lock_guard<std::mutex> lock(spawnMutex);SECURITY_ATTRIBUTES sa{sizeof(sa),nullptr,TRUE};
  HANDLE out=CreateFileW(log.c_str(),GENERIC_WRITE,FILE_SHARE_READ,&sa,CREATE_ALWAYS,FILE_ATTRIBUTE_NORMAL,nullptr);
  HANDLE in=CreateFileW(L"NUL",GENERIC_READ,FILE_SHARE_READ|FILE_SHARE_WRITE,&sa,OPEN_EXISTING,FILE_ATTRIBUTE_NORMAL,nullptr);
  if(out==INVALID_HANDLE_VALUE||in==INVALID_HANDLE_VALUE){if(out!=INVALID_HANDLE_VALUE)CloseHandle(out);if(in!=INVALID_HANDLE_VALUE)CloseHandle(in);return false;}
  STARTUPINFOW si{};si.cb=sizeof(si);si.dwFlags=STARTF_USESTDHANDLES;si.hStdInput=in;si.hStdOutput=si.hStdError=out;
  BOOL ok=CreateProcessW(exe.c_str(),buf.data(),nullptr,nullptr,TRUE,CREATE_NO_WINDOW,nullptr,nullptr,&si,&pi);CloseHandle(in);CloseHandle(out);if(!ok)return false;
 }
 CloseHandle(pi.hThread);auto start=GetTickCount64(),lastProgress=start;bool interrupted=false;ULONGLONG lastPoll=0;int64_t progressFrame=0,progressUs=0;if(stalled)*stalled=false;
 for(;;){DWORD wait=WaitForSingleObject(pi.hProcess,100);if(wait==WAIT_OBJECT_0)break;auto now=GetTickCount64();bool noProgress=false;
  if(!progress.empty()&&now-lastPoll>=1000){lastPoll=now;if(ReadEncodeProgress(progress,progressFrame,progressUs))lastProgress=now;noProgress=now-lastProgress>120000;if(noProgress&&stalled)*stalled=true;}
  if(wait==WAIT_FAILED||(!independent&&Stopping())||now-start>timeout||noProgress){interrupted=true;TerminateProcess(pi.hProcess,1);WaitForSingleObject(pi.hProcess,INFINITE);break;}}
 DWORD code=1;GetExitCodeProcess(pi.hProcess,&code);CloseHandle(pi.hProcess);return !interrupted&&code==0;
}
struct MediaInfo {int width=0,height=0,channels=0,sampleRate=0;bool audio=false,video=false,h264=false;double duration=0;int64_t videoRate=0;};
static int64_t ParseRate(const std::string& v){try{size_t n=0;auto rate=std::stoll(v,&n);return n==v.size()&&rate>0&&rate<=1000000000LL?rate:0;}catch(...){return 0;}}
static MediaInfo ParseProbe(const std::string& text){
 MediaInfo info,stream;std::string type;std::istringstream in(text);std::string line;
 while(std::getline(in,line)){if(!line.empty()&&line.back()=='\r')line.pop_back();
  if(line=="[STREAM]"){stream=MediaInfo{};type.clear();continue;}
  if(line=="[/STREAM]"){if(type=="video"&&!info.video){info.video=true;info.h264=stream.h264;info.width=stream.width;info.height=stream.height;info.videoRate=stream.videoRate;}else if(type=="audio"&&!info.audio){info.audio=true;info.channels=stream.channels;info.sampleRate=stream.sampleRate;}continue;}
  auto eq=line.find('=');if(eq==std::string::npos)continue;auto k=line.substr(0,eq),v=line.substr(eq+1);
  if(k=="codec_type")type=v;else if(k=="codec_name"&&v=="h264")stream.h264=true;else if(k=="width")stream.width=std::stoi(v);else if(k=="height")stream.height=std::stoi(v);else if(k=="channels")stream.channels=std::stoi(v);else if(k=="sample_rate")stream.sampleRate=std::stoi(v);else if(k=="bit_rate")stream.videoRate=ParseRate(v);else if(k=="duration")info.duration=std::stod(v);
 }return info;
}
static MediaInfo Probe(const RenderSpec& s,const std::wstring& path,const fs::path& log,bool independent=false){if(!RunProcess(s.ffprobe,{L"-v",L"error",L"-show_entries",L"stream=codec_type,codec_name,width,height,channels,sample_rate,bit_rate:format=duration",L"-of",L"default",path},log,independent?5000:30000,independent))throw std::runtime_error("FFprobe failed");auto p=ParseProbe(ReadBytes(log));if(!p.video||p.width<=0||p.height<=0||!std::isfinite(p.duration)||p.duration<=0)throw std::runtime_error("Invalid video metadata");return p;}
// Probe one representative clip in the background; rendering probes each source independently.
static std::thread sampleThread;
static std::atomic_bool sampleDone{false},sampleStop{false};
static uint64_t sampleGeneration=0,sampleRunningGeneration=0;
static bool sampleRequested=false,sampleKnown=false;static int64_t sampleRate=0,sampleResult=0;
static int QualityChoice(){int i=int(SendMessageW(qualityBox,CB_GETCURSEL,0,0));return i>=0&&i<=CUSTOM_QUALITY?i:0;}
static int64_t CustomRate(){wchar_t text[32]{};GetWindowTextW(customBox,text,int(std::size(text)));return ParseCustomMbps(text);}
static bool ValidQuality(){return QualityChoice()!=CUSTOM_QUALITY||CustomRate()>0;}
static std::wstring QualityName(int choice,int64_t custom){return choice==CUSTOM_QUALITY?L"Custom - "+RateText(custom):FixedRate(choice)>0?RateText(FixedRate(choice)):L"Match source (6 Mbps if unknown)";}
static void RefreshSampleLabel(){
 if(paths.empty()){Text(sourceLabel,L"No recordings selected");return;}
 auto label=std::to_wstring(paths.size())+L" recordings selected | First clip: ";
 if(!ffFound)label+=L"FFprobe missing";else if(!sampleKnown)label+=L"checking...";else {label+=RateText(sampleRate);auto rate=FixedRate(QualityChoice(),CustomRate());if(sampleRate>0&&rate>sampleRate)label+=L" (target above source)";}
 if(!ValidQuality())label+=L" | Custom bitrate invalid";
 Text(sourceLabel,label);
}
static void RequestSample(){++sampleGeneration;sampleKnown=false;sampleRate=0;sampleRequested=!paths.empty()&&ffFound;RefreshSampleLabel();}
static void SampleTick(){
 if(sampleThread.joinable()&&sampleDone.load()){sampleThread.join();if(sampleRunningGeneration==sampleGeneration){sampleRate=sampleResult;sampleKnown=true;RefreshSampleLabel();}}
 if(sampleThread.joinable()||!sampleRequested||rendering||sampleStop.load())return;
 sampleRequested=false;sampleRunningGeneration=sampleGeneration;sampleDone=false;
 auto path=paths.front(),probe=(fs::path(ffDir)/L"ffprobe.exe").wstring();
 try{sampleThread=std::thread([path,probe]{int64_t result=0;wchar_t folder[MAX_PATH+1]{},temp[MAX_PATH+1]{};DWORD n=GetTempPathW(MAX_PATH,folder);if(n>0&&n<MAX_PATH&&GetTempFileNameW(folder,L"TCE",0,temp)){try{RenderSpec spec;spec.ffprobe=probe;result=Probe(spec,path,temp,true).videoRate;}catch(...){}DeleteFileW(temp);}sampleResult=result;sampleDone=true;});}
 catch(...){sampleKnown=true;sampleRate=0;RefreshSampleLabel();}
}
static void StopSample(){sampleStop=true;if(sampleThread.joinable())sampleThread.join();}
static bool ValidCut(const MediaInfo& in,const MediaInfo& out,Ms expected){return out.video&&out.h264&&out.width==in.width&&out.height==in.height&&out.audio==in.audio&&(!in.audio||(out.channels==in.channels&&out.sampleRate==in.sampleRate))&&std::abs(out.duration-double(expected)/1000.0)<=0.25;}
static void RenderOne(const RenderSpec& s,size_t i,const fs::path& stage,const fs::path& logs){
 const auto& j=s.jobs[i];auto target=stage/j.name;auto log=logs/std::to_wstring(i+1);if(!EqualFinger(j.fingerprint,Finger(j.source)))throw std::runtime_error("Source changed since selection");
 Detail((j.copy?L"Copying ":L"Encoding ")+j.name);
 if(j.copy){if(!CopyFileW(j.source.c_str(),target.c_str(),TRUE))throw std::runtime_error("Copy failed");if(!Finger(target.wstring()).valid||Finger(target.wstring()).size!=j.fingerprint.size)throw std::runtime_error("Copied size mismatch");++copiedCount;WriteLog(log.wstring()+L"-result.txt",L"Copied unchanged: "+j.name);}
 else{
  auto info=Probe(s,j.source,log.wstring()+L"-source.txt");if(double(j.end)/1000.0>info.duration+0.25)throw std::runtime_error("Approved cut exceeds source duration");
  auto rate=TargetRate(s.quality,info.videoRate,s.customRate);WriteLog(log.wstring()+L"-rate.txt",L"Source video: "+RateText(info.videoRate)+L" | Target: "+RateText(rate)+(s.quality==0&&info.videoRate<=0?L" (unknown source; fallback)":L""));
  bool ok=false;bool gpu=s.gpu;if(gpu){ok=RunProcess(s.ffmpeg,EncodeArgs(j,target.wstring(),true,rate),log.wstring()+L"-nvenc.txt");if(!ok&&!Stopping()){++fallbackCount;std::error_code ec;fs::remove(target,ec);if(ec)throw std::runtime_error("Cannot remove incomplete encoding");Detail(L"NVENC failed; CPU fallback: "+j.name);}}
  if(!ok&&!Stopping()){gpu=false;ok=RunProcess(s.ffmpeg,EncodeArgs(j,target.wstring(),false,rate),log.wstring()+L"-cpu.txt");}if(!ok)throw std::runtime_error("FFmpeg encode failed or canceled");
  auto result=Probe(s,target.wstring(),log.wstring()+L"-output.txt");if(!ValidCut(info,result,j.end-j.start))throw std::runtime_error("Rendered output failed metadata/duration check");if(gpu)++gpuCount;else ++cpuCount;WriteLog(log.wstring()+L"-result.txt",std::wstring(gpu?L"NVENC":L"CPU")+L" | "+j.name+L" | actual duration s: "+std::to_wstring(result.duration)+L" | output video: "+RateText(result.videoRate));
 }
 if(!EqualFinger(j.fingerprint,Finger(j.source)))throw std::runtime_error("Source changed during rendering");++stagedCount;
}
static std::wstring RunId(){return std::to_wstring(GetCurrentProcessId())+L"-"+std::to_wstring(GetTickCount64());}
// Delete only job files in the staging directory created by this run. No recursive removal.
// Unexpected contents, reparse points, or locked files are retained and reported.
static bool CleanupCanceledStage(const fs::path& stage,const std::vector<RenderJob>& jobs){
 DWORD attr=GetFileAttributesW(stage.c_str());
 if(attr==INVALID_FILE_ATTRIBUTES)return GetLastError()==ERROR_FILE_NOT_FOUND||GetLastError()==ERROR_PATH_NOT_FOUND;
 if(!(attr&FILE_ATTRIBUTE_DIRECTORY)||(attr&FILE_ATTRIBUTE_REPARSE_POINT))return false;
 for(const auto& job:jobs){auto file=stage/job.name;
  DWORD a=GetFileAttributesW(file.c_str());if(a==INVALID_FILE_ATTRIBUTES)continue;
  if((a&FILE_ATTRIBUTE_DIRECTORY)||(a&FILE_ATTRIBUTE_REPARSE_POINT))continue;
  DeleteFileW(file.c_str());
 }
 return RemoveDirectoryW(stage.c_str())!=FALSE;
}
static void RenderBatch(RenderSpec s){
 fs::path stage,logs;size_t published=0;bool stageCreated=false;
 try{
  auto id=RunId();wchar_t base[32768]{};DWORD n=GetEnvironmentVariableW(L"LOCALAPPDATA",base,DWORD(std::size(base)));if(!n||n>=std::size(base))throw std::runtime_error("LOCALAPPDATA unavailable");logs=fs::path(base)/L"TrailCamEditor"/L"RenderLogs"/id;fs::create_directories(logs);
  stage=fs::path(s.dest)/(L".TCE-staging-"+id);if(!fs::create_directory(stage))throw std::runtime_error("Cannot create unique staging folder");stageCreated=true;
  Detail(L"Checking FFmpeg and FFprobe...");if(!RunProcess(s.ffmpeg,{L"-version"},logs/L"ffmpeg-version.txt",15000)||!RunProcess(s.ffprobe,{L"-version"},logs/L"ffprobe-version.txt",15000))throw std::runtime_error("FFmpeg or FFprobe could not start");
  for(auto& j:s.jobs)WriteLog(logs/L"plan.tsv",j.name+L"\t"+j.source+L"\t"+Seconds(j.start)+L"\t"+Seconds(j.end)+L"\t"+(j.copy?L"copy":L"encode"));
  std::atomic_size_t next{0};auto work=[&]{while(!Stopping()){size_t i=next.fetch_add(1);if(i>=s.jobs.size())break;try{RenderOne(s,i,stage,logs);}catch(const std::exception& e){if(!stopRender.load()&&!renderFailed.load()){std::string m=e.what();FailRender(s.jobs[i].name+L": "+std::wstring(m.begin(),m.end()));}break;}catch(...){FailRender(L"Unexpected worker error");break;}}};
  {std::vector<std::jthread> pool;for(int k=0;k<std::min<int>(s.workers,int(s.jobs.size()));++k)pool.emplace_back(work);}
  if(Stopping())throw std::runtime_error("Rendering stopped before publishing");if(stagedCount!=s.jobs.size())throw std::runtime_error("Incomplete staging");
  // All originals and output names are checked again before publishing. MoveFileEx without REPLACE_EXISTING protects even against late collisions.
  for(auto& p:s.sources)if(!EqualFinger(p.second,Finger(p.first)))throw std::runtime_error("Source changed before publishing");
  for(auto& j:s.jobs)if(fs::exists(fs::path(s.dest)/j.name))throw std::runtime_error("Output appeared during rendering; no files overwritten");
  if(Stopping())throw std::runtime_error("Canceled before publishing");publishing=true;
  if(Stopping())throw std::runtime_error("Canceled before publishing");
  for(auto& j:s.jobs){Detail(L"Publishing "+j.name);auto dst=fs::path(s.dest)/j.name;if(!MoveFileExW((stage/j.name).c_str(),dst.c_str(),0))throw std::runtime_error("Publishing failed; existing files were not overwritten");++published;++publishedCount;WriteLog(logs/L"published.txt",dst.wstring());}
  std::error_code ec;fs::remove(stage,ec);WriteLog(logs/L"summary.txt",L"Completed: "+std::to_wstring(published)+L" files; originals unchanged.");
  {std::lock_guard<std::mutex> lock(renderMutex);renderResult=L"Finalized "+std::to_wstring(published)+L" videos.\nCopied: "+std::to_wstring(copiedCount.load())+L" | NVENC: "+std::to_wstring(gpuCount.load())+L" | CPU: "+std::to_wstring(cpuCount.load())+L" | Excluded sources: "+std::to_wstring(s.excluded)+L"\nNVENC fallback attempts: "+std::to_wstring(fallbackCount.load())+L"\nOriginals untouched.\n\nOutput: "+s.dest+L"\nLogs: "+logs.wstring();if(ec)renderResult+=L"\nEmpty staging folder could not be removed: "+stage.wstring();}
 }catch(const std::exception& e){
  // Workers have joined and child processes have exited before the catch is reached.
  bool canceled=stopRender.load()&&!renderFailed.load()&&published==0;bool cleaned=false;
  if(canceled&&stageCreated){Detail(L"Cleaning up canceled batch...");try{cleaned=CleanupCanceledStage(stage,s.jobs);}catch(...){} }
  if(canceled&&!logs.empty()){try{WriteLog(logs/L"summary.txt",!stageCreated?L"Canceled before staging.":cleaned?L"Canceled; staging removed.":L"Canceled; staging cleanup incomplete.");}catch(...){} }
  std::string m=e.what();std::lock_guard<std::mutex> lock(renderMutex);
  if(renderResult.empty())renderResult=canceled?L"Finalization canceled.":std::wstring(m.begin(),m.end());
  renderResult+=L"\nPublished files: "+std::to_wstring(published)+L". Originals untouched. No existing outputs overwritten.";
  if(stageCreated)renderResult+=cleaned?L"\nTemporary staging folder removed.":(canceled?L"\nStaging cleanup incomplete: ":L"\nStaging retained for inspection: ")+stage.wstring();
  if(!logs.empty())renderResult+=L"\nLogs: "+logs.wstring();renderFailed=true;
 }
 catch(...){FailRender(L"Unexpected rendering error. Inspect staging and output; originals were not modified.");}
 renderDone=true;
}

// Compilation is independent of individual clip finalization. All video encodes read
// originals; numbered intermediates use PCM and are joined by video stream copy.
struct CompileOptions {
 std::wstring file;int codec=2,workers=4;int64_t rate=3000000;int fadeMs=1000;int channels=1,preset=5;
 bool opening=true,closing=true,dates=true,audio=true,cudaDecode=false;
};
static const wchar_t* CompileAudioLayout(int channels){return channels==2?L"stereo":L"mono";}
static const wchar_t* CompilePreset(int preset){return preset==7?L"p7":L"p5";}
static const wchar_t* CompileCodec(int c){return c==0?L"h264":c==1?L"hevc":L"av1";}
static const wchar_t* CompileEncoder(int c){return c==0?L"h264_nvenc":c==1?L"hevc_nvenc":L"av1_nvenc";}
static const wchar_t* CompileTag(int c){return c==0?L"avc1":c==1?L"hvc1":L"av01";}
static int64_t CompileMaxRate(int c){return c==1?15000000:40000000;}
static int64_t FrameCount(Ms span){return std::max<int64_t>(1,(span*30+500)/1001);}
static int64_t FrameUs(int64_t n){return (n*100100+1)/3;}
static int64_t FrameSamples(int64_t n){return (n*8008+2)/5;}
static std::wstring DecimalUs(int64_t n){return std::to_wstring(n/1000000)+L"."+std::to_wstring(1000000+n%1000000).substr(1);}
struct CompileJob {std::wstring source,date,name;Fingerprint finger;Ms start=0,end=0,length=0,lastMarker=-1;int64_t frames=0,samples=0,durationUs=0;bool fadeIn=false,fadeOut=false,hasAudio=false,cudaEligible=false;};
enum class DateFades { Filename, Calendar, Manual, MissingName, MissingTime };
static bool CanFadeDates(DateFades rule){
 return rule==DateFades::Filename||rule==DateFades::Calendar;
}
static const wchar_t* DateFadeNote(DateFades rule,bool usedModified){
 switch(rule){
 case DateFades::Manual:return L"Date fades unavailable in Manual order. Choose a date or filename sort.";
 case DateFades::MissingName:return L"Date fades require timestamped names in A-Z or Z-A. Try the calendar sort.";
 case DateFades::MissingTime:return L"Date fades unavailable. An approved clip has no usable calendar date.";
 case DateFades::Calendar:return usedModified?
  L"Local calendar dates include file modification dates for missing MP4 times.":
  L"Calendar order uses MP4 creation dates in your local time zone.";
 default:return L"Date fades use the dates in approved recording filenames.";
 }
}
struct CompileSpec {DateFades dateRule=DateFades::Filename;bool usedModified=false;CompileOptions options;std::wstring ffmpeg,ffprobe,session,runId;std::vector<CompileJob> jobs;std::vector<std::pair<std::wstring,Fingerprint>> sources;size_t excluded=0;int64_t totalFrames=0;};
struct DurationCorrection {std::wstring source;Fingerprint finger;Ms oldLength=0,newLength=0;};
// Only the render worker writes this vector, and the UI reads it after join.
static std::vector<DurationCorrection> completedDurationCorrections;
static bool compiling=false;
static std::wstring lastCompileReport,activeCompileId;
static std::wstring CompileStamp(){SYSTEMTIME t{};GetLocalTime(&t);wchar_t b[40]{};swprintf_s(b,L"%04u%02u%02u-%02u%02u%02u",unsigned(t.wYear),unsigned(t.wMonth),unsigned(t.wDay),unsigned(t.wHour),unsigned(t.wMinute),unsigned(t.wSecond));return b;}
static std::wstring CompileRunId(const std::wstring& session,const std::wstring& outputFile){
 auto stem=session.empty()?L"Untitled-"+fs::path(outputFile).stem().wstring():fs::path(session).stem().wstring();
 for(auto& c:stem)if(c<32||std::wstring(L"<>:\"/\\|?*").find(c)!=std::wstring::npos)c=L'_';
 if(stem.size()>60){stem.resize(60);if(stem.back()>=0xD800&&stem.back()<=0xDBFF)stem.pop_back();}return stem+L"__"+CompileStamp()+L"__"+RunId();
}
static std::atomic_int compilePhase{0}; // 0 probe/normalize, 1 join, 2 verify, 3 publish
static std::wstring LocalCalendarDay(uint64_t stamp){
 if(!stamp)return {};
 FILETIME time{static_cast<DWORD>(stamp),static_cast<DWORD>(stamp>>32)};
 SYSTEMTIME utc{},local{};
 if(!FileTimeToSystemTime(&time,&utc)||!SystemTimeToTzSpecificLocalTimeEx(nullptr,&utc,&local)
    ||local.wYear<1||local.wYear>9999)return {};
 wchar_t day[16]{};
 swprintf_s(day,L"%04u-%02u-%02u",unsigned(local.wYear),unsigned(local.wMonth),unsigned(local.wDay));
 return day;
}
// A filename is an optional source of dates, never an admission test for an MP4.
static std::wstring ClipDate(const std::wstring& path){
 auto n=Name(path);if(n.size()!=23||!SamePath(n.substr(19),L".mp4"))return {};
 for(size_t i=0;i<19;++i){wchar_t sep=i==4||i==7||i==13||i==16?L'-':i==10?L'_':0;if(sep?n[i]!=sep:n[i]<L'0'||n[i]>L'9')return {};}
 auto y=std::stoi(n.substr(0,4)),m=std::stoi(n.substr(5,2)),d=std::stoi(n.substr(8,2));
 if(!std::chrono::year_month_day(std::chrono::year(y),std::chrono::month(unsigned(m)),std::chrono::day(unsigned(d))).ok()||y<1||std::stoi(n.substr(11,2))>23||std::stoi(n.substr(14,2))>59||std::stoi(n.substr(17,2))>59)return {};
 return n.substr(0,10);
}
static void ApplyCompileFades(CompileSpec& s){
 s.options.dates=s.options.dates&&CanFadeDates(s.dateRule);
 for(size_t i=0;i<s.jobs.size();++i){
  auto& j=s.jobs[i];
  j.fadeIn=i==0?s.options.opening:s.options.dates&&j.date!=s.jobs[i-1].date;
  j.fadeOut=i+1==s.jobs.size()?s.options.closing:s.options.dates&&j.date!=s.jobs[i+1].date;
 }
}
static void PrepareCompileJobs(CompileSpec& s,const std::vector<std::wstring>& files,
                               const std::vector<EditPlan>& edits,const std::vector<Fingerprint>& fingers,
                               ordering::Mode mode){
 if(files.size()!=edits.size()||files.size()!=fingers.size()||files.empty())throw std::runtime_error("Invalid compilation session");
 // Unique paths, not unique basenames. Intermediate names are numeric.
 std::set<std::wstring,OrdinalLess> seen;
 const bool calendar=ordering::Column(mode)==ordering::Mode::Date;
 s.dateRule=calendar?DateFades::Calendar:mode==ordering::Mode::Manual?DateFades::Manual:DateFades::Filename;
 for(size_t i=0;i<files.size();++i){
  const auto& p=edits[i];const auto& finger=fingers[i];
  if(!finger.valid)throw std::runtime_error("Invalid source fingerprint");
  if(!seen.insert(files[i]).second)throw std::runtime_error("Duplicate source path in the batch queue");
  s.sources.push_back({files[i],finger});
  if(p.state==EditPlan::State::Excluded){++s.excluded;continue;}
  if(p.state!=EditPlan::State::Approved||p.pending>=0||p.length<=0)throw std::runtime_error("Review every recording before compilation");
  auto name=Name(files[i]);
  auto date=calendar?LocalCalendarDay(finger.calendarStamp):ClipDate(files[i]);
  if(calendar&&finger.usedModified)s.usedModified=true;
  if(date.empty()&&mode!=ordering::Mode::Manual)s.dateRule=calendar?DateFades::MissingTime:DateFades::MissingName;
  auto intervals=p.Segments();if(s.jobs.size()+intervals.size()>100000)throw std::runtime_error("Compilation is limited to 100,000 retained segments");if(intervals.empty())throw std::runtime_error("Empty approved plan");
  for(auto x:intervals){if(x.a<0||x.b<=x.a||x.b>p.length)throw std::runtime_error("Invalid approved segment");CompileJob j;j.source=files[i];j.date=date;j.name=name;j.finger=fingers[i];j.start=x.a;j.end=x.b;j.length=p.length;j.lastMarker=LastExplicitMarker(p);j.frames=FrameCount(x.b-x.a);j.samples=FrameSamples(s.totalFrames+j.frames)-FrameSamples(s.totalFrames);j.durationUs=FrameUs(s.totalFrames+j.frames)-FrameUs(s.totalFrames);s.totalFrames+=j.frames;s.jobs.push_back(std::move(j));}
 }
 if(s.jobs.empty())throw std::runtime_error("No approved footage to compile");
 ApplyCompileFades(s);
}
static std::wstring StageName(size_t i,int codec){auto n=std::to_wstring(i+1);if(n.size()<6)n.insert(0,6-n.size(),L'0');return n+(codec==2?L".mp4":L".mov");}
static std::vector<std::wstring> CompileEncodeArgs(const CompileSpec& s,const CompileJob& j,const std::wstring& target,bool cuda=false){
 auto& o=s.options;auto f=std::min<int64_t>((int64_t(o.fadeMs)*30+500)/1001,(j.frames-1)/2);
 std::wstring vf=L"setpts=PTS-STARTPTS,fps=30000/1001:round=near,scale=1920:1080:force_original_aspect_ratio=decrease:force_divisible_by=2,pad=1920:1080:(ow-iw)/2:(oh-ih)/2:black,setsar=1,format=yuv420p,tpad=stop_mode=clone:stop_duration=1,trim=end_frame="+std::to_wstring(j.frames)+L",setpts=PTS-STARTPTS";
 if(cuda)vf=L"hwdownload,format=nv12,format=yuv420p,"+vf;
 if(f&&j.fadeIn)vf+=L",fade=t=in:s=0:n="+std::to_wstring(f);if(f&&j.fadeOut)vf+=L",fade=t=out:s="+std::to_wstring(j.frames-1-f)+L":n="+std::to_wstring(f);
 std::wstring af=L"aresample=48000:async=1:first_pts=0,aformat=channel_layouts="+std::wstring(CompileAudioLayout(o.channels))+L",apad,atrim=end_sample="+std::to_wstring(j.samples)+L",asetpts=PTS-STARTPTS";
 auto afs=std::min<int64_t>(FrameSamples(f),j.samples/2);if(o.audio&&afs){if(j.fadeIn)af+=L",afade=t=in:ss=0:ns="+std::to_wstring(afs);if(j.fadeOut)af+=L",afade=t=out:ss="+std::to_wstring(j.samples-afs)+L":ns="+std::to_wstring(afs);}
 std::vector<std::wstring> a={L"-hide_banner",L"-loglevel",L"warning",L"-nostdin",L"-n",L"-ss",Seconds(j.start),L"-accurate_seek"};
 if(cuda)a.insert(a.end(),{L"-hwaccel",L"cuda",L"-hwaccel_output_format",L"cuda"});a.insert(a.end(),{L"-i",j.source});
 if(!j.hasAudio)a.insert(a.end(),{L"-f",L"lavfi",L"-i",L"anullsrc=r=48000:cl="+std::wstring(CompileAudioLayout(o.channels))});
 a.insert(a.end(),{L"-map",L"0:v:0",L"-map",j.hasAudio?L"0:a:0":L"1:a:0",L"-filter_threads",L"2",L"-vf",vf,L"-af",af,L"-c:v",CompileEncoder(o.codec),L"-preset",CompilePreset(o.preset),L"-rc",L"vbr",L"-b:v",std::to_wstring(o.rate),L"-maxrate",std::to_wstring((o.rate*4+1)/3),L"-bufsize",std::to_wstring(o.rate*2)});
 if(o.codec!=2)a.insert(a.end(),{L"-profile:v",o.codec==1?L"main":L"high",L"-level:v",L"4.1"});
 a.insert(a.end(),{L"-pix_fmt",L"yuv420p",L"-g",L"60",L"-bf",L"0",L"-r",L"30000/1001",L"-fps_mode",L"cfr",L"-video_track_timescale",L"30000",L"-c:a",L"pcm_s16le",L"-ar",L"48000",L"-ac",std::to_wstring(o.channels),L"-map_metadata",L"-1",L"-map_chapters",L"-1"});
 if(o.codec!=0)a.insert(a.end(),{L"-tag:v",CompileTag(o.codec)});a.push_back(target);return a;
}
static std::vector<std::wstring> CompileJoinArgs(const CompileSpec& s,const std::wstring& manifest,const std::wstring& target){
 std::vector<std::wstring> a={L"-hide_banner",L"-loglevel",L"warning",L"-nostdin",L"-n",L"-f",L"concat",L"-safe",L"1",L"-i",manifest,L"-map",L"0:v:0",L"-map",L"0:a:0",L"-c:v",L"copy",L"-c:a",L"aac",L"-b:a",L"192k",L"-ar",L"48000",L"-ac",std::to_wstring(s.options.channels),L"-video_track_timescale",L"30000",L"-movflags",L"+faststart"};if(s.options.codec!=0)a.insert(a.end(),{L"-tag:v",CompileTag(s.options.codec)});a.push_back(target);return a;
}
struct CompileMedia {using Fields=std::map<std::string,std::string>;std::vector<Fields> video,audio;Fields format;};
static CompileMedia ParseCompileProbe(const std::string& text){
 CompileMedia out;CompileMedia::Fields fields;std::string section,line;std::istringstream in(text);
 while(std::getline(in,line)){if(!line.empty()&&line.back()=='\r')line.pop_back();if(line=="[STREAM]"||line=="[FORMAT]"){fields.clear();section=line;continue;}if(line=="[/STREAM]"&&section=="[STREAM]"){auto t=fields["codec_type"];if(t=="video")out.video.push_back(fields);else if(t=="audio")out.audio.push_back(fields);section.clear();continue;}if(line=="[/FORMAT]"&&section=="[FORMAT]"){out.format=fields;section.clear();continue;}auto pos=line.find('=');if(!section.empty()&&pos!=std::string::npos)fields[line.substr(0,pos)]=line.substr(pos+1);}
 return out;
}
static std::string Field(const CompileMedia::Fields& f,const char* k){auto i=f.find(k);return i==f.end()?"":i->second;}
static int64_t CInt(const CompileMedia::Fields& f,const char* k){auto v=Field(f,k);size_t p=0;auto n=std::stoll(v,&p);if(p!=v.size())throw std::runtime_error("Invalid integer metadata");return n;}
static double CNum(const CompileMedia::Fields& f,const char* k){auto v=Field(f,k);size_t p=0;auto n=std::stod(v,&p);if(p!=v.size()||!std::isfinite(n))throw std::runtime_error("Invalid numeric metadata");return n;}
static double CDuration(const CompileMedia::Fields& f){return CNum(f,"duration");}
// A long audio/container tail is corrected only when metadata is unambiguous.
// Leave nonzero stream starts, missing durations and small discrepancies alone.
struct SourceVideoTiming {double video=0,container=0,start=0;};
static SourceVideoTiming ReadSourceTiming(const CompileMedia& media){
 if(media.video.size()!=1)throw std::runtime_error("Expected exactly one original video stream");
 return {CDuration(media.video.front()),CDuration(media.format),CNum(media.video.front(),"start_time")};
}
static constexpr double VIDEO_TAIL_TOLERANCE=.250001;
static Ms LongVideoLimit(const SourceVideoTiming& t,Ms reported){
 if(!std::isfinite(t.video)||!std::isfinite(t.container)||!std::isfinite(t.start)||t.video<=0||t.container<=0||t.container>86400||std::abs(t.start)>.000001||t.container-t.video<=VIDEO_TAIL_TOLERANCE||reported<=0||double(reported)/1000.0-t.video<=VIDEO_TAIL_TOLERANCE||std::abs(t.container-double(reported)/1000.0)>VIDEO_TAIL_TOLERANCE)return 0;
 // Floor to milliseconds, allowing only floating point representation noise.
 auto limit=Ms(std::floor(t.video*1000.0+1e-7));return limit>0&&limit<reported?limit:0;
}
static bool ConstrainCompileJob(CompileJob& j,Ms limit){
 if(limit<=0||limit>=j.length||j.lastMarker>limit||j.start>=limit)return false;
 j.length=limit;j.end=std::min(j.end,limit);return true;
}
// VLC editing lengths can reflect the MP4 container (often the audio track),
// not just the video stream. Accept a matching container duration, but never
// invent substantial missing pictures. The existing tpad filter supplies at
// most a short, explicitly logged freeze at a retained interval's end.
static double CheckCompileSourceDuration(const CompileMedia& media,const CompileJob& j){
 if(media.video.size()!=1)throw std::runtime_error("Expected exactly one original video stream");
 double video=CDuration(media.video.front()),plan=double(j.length)/1000.0;
 constexpr double tolerance=VIDEO_TAIL_TOLERANCE;
 if(video<=0)throw std::runtime_error("Invalid original video duration");
 bool matched=std::abs(video-plan)<=tolerance;
 auto raw=Field(media.format,"duration");
 if(!matched&&!raw.empty()&&raw!="N/A"){double container=CDuration(media.format);matched=container>0&&std::abs(container-plan)<=tolerance;}
 if(!matched)throw std::runtime_error("Original video/container duration differs from editing plan");
 double start=double(j.start)/1000.0,end=double(j.end)/1000.0;
 if(start>=video)throw std::runtime_error("Approved segment starts beyond available video; review its boundaries");
 if(end-video>tolerance)throw std::runtime_error("Approved segment exceeds available video by more than 250 ms; review its endpoint");
 return std::max(0.0,end-video);
}
static CompileMedia CompileProbe(const CompileSpec& s,const std::wstring& file,const fs::path& log,bool independent=false){
 if(!RunProcess(s.ffprobe,{L"-v",L"error",L"-show_entries",L"stream=codec_type,codec_name,codec_tag_string,width,height,pix_fmt,avg_frame_rate,nb_frames,start_time,duration,duration_ts,time_base,sample_rate,channels:format=duration",L"-of",L"default",file},log,independent?5000:30000,independent))throw std::runtime_error("Compilation FFprobe failed");return ParseCompileProbe(ReadBytes(log));
}
// GUI cache is keyed by source path, file fingerprint and FFprobe executable.
// Failed probes are not cached; compilation always re-probes the originals.
struct TimingCacheEntry {Fingerprint source,tool;std::wstring probe;SourceVideoTiming timing;};
static std::map<std::wstring,TimingCacheEntry> timingCache;
static Ms CachedVideoLimit(const std::wstring& path,Ms reported,Fingerprint expected){
 if(!ffFound||!EqualFinger(expected,Finger(path)))return 0;
 try{
  auto probe=(fs::path(ffDir)/L"ffprobe.exe").wstring();auto tool=Finger(probe);if(!tool.valid)return 0;
  auto it=timingCache.find(path);if(it!=timingCache.end()&&EqualFinger(it->second.source,expected)&&EqualFinger(it->second.tool,tool)&&SamePath(it->second.probe,probe))return LongVideoLimit(it->second.timing,reported);
  wchar_t folder[MAX_PATH+1]{},temp[MAX_PATH+1]{};DWORD n=GetTempPathW(MAX_PATH,folder);if(!n||n>=MAX_PATH||!GetTempFileNameW(folder,L"TCE",0,temp))return 0;
  SourceVideoTiming timing;bool ok=false;
  try{CompileSpec spec;spec.ffprobe=probe;timing=ReadSourceTiming(CompileProbe(spec,path,temp,true));ok=timing.video>0&&timing.container>0;}catch(...){}
  DeleteFileW(temp);if(!ok||!EqualFinger(expected,Finger(path))||!EqualFinger(tool,Finger(probe)))return 0;
  if(timingCache.size()>=MAX_PROJECT_CLIPS)timingCache.clear();timingCache[path]={expected,tool,probe,timing};return LongVideoLimit(timing,reported);
 }catch(...){return 0;}
}
static void LogDurationAdjustment(const std::wstring& source,Ms before,Ms after){
 try{auto dir=fs::path(KnownFolder(FOLDERID_LocalAppData))/L"TrailCamEditor";if(!dir.is_absolute())return;fs::create_directories(dir);WriteLog(dir/L"DurationAdjustments.log",L"1.0.6.0 | "+Name(source)+L" | container/plan "+Seconds(before)+L" s | usable video "+Seconds(after)+L" s | non-video tail omitted");}catch(...){/* Diagnostics must not interrupt review. */}
}
static void VerifyCompileMedia(const CompileMedia& m,int codec,int64_t frames,int64_t samples,bool final,int channels){
 if(m.video.size()!=1||m.audio.size()!=1)throw std::runtime_error("Expected exactly one video and one audio stream");const auto& v=m.video[0];const auto& a=m.audio[0];
 if(Field(v,"codec_name")!=Utf8(CompileCodec(codec))||Field(v,"pix_fmt")!="yuv420p"||CInt(v,"width")!=1920||CInt(v,"height")!=1080||CInt(v,"nb_frames")!=frames||Field(v,"time_base")!="1/30000"||CInt(v,"duration_ts")!=frames*1001||(!final&&Field(v,"avg_frame_rate")!="30000/1001")|| (codec!=0&&Field(v,"codec_tag_string")!=Utf8(CompileTag(codec))))throw std::runtime_error("Compilation video metadata/frame verification failed");
 if(Field(a,"codec_name")!=(final?"aac":"pcm_s16le")||CInt(a,"sample_rate")!=48000||CInt(a,"channels")!=channels)throw std::runtime_error("Compilation audio format verification failed");
 if(final){if(std::abs(CDuration(a)-double(frames)*1001/30000)>.1)throw std::runtime_error("Final AAC duration mismatch");}else if(Field(a,"time_base")!="1/48000"||CInt(a,"duration_ts")!=samples)throw std::runtime_error("PCM sample count mismatch");
}
static std::string DecoderConfig(const CompileSpec& s,const fs::path& file,const fs::path& log){
 if(!RunProcess(s.ffprobe,{L"-v",L"error",L"-select_streams",L"v:0",L"-show_entries",L"stream=extradata",L"-show_data",L"-of",L"default=noprint_wrappers=1",file.wstring()},log,30000))throw std::runtime_error("Decoder configuration probe failed");auto data=ReadBytes(log);if(data.find("00000000:")==std::string::npos)throw std::runtime_error("Missing decoder configuration");return data;
}
static bool CleanCompileStage(const fs::path& stage,const CompileSpec& s){
 DWORD attr=GetFileAttributesW(stage.c_str());if(attr==INVALID_FILE_ATTRIBUTES||!(attr&FILE_ATTRIBUTE_DIRECTORY)||(attr&FILE_ATTRIBUTE_REPARSE_POINT))return false;
 auto remove=[&](const fs::path& p){DWORD a=GetFileAttributesW(p.c_str());if(a!=INVALID_FILE_ATTRIBUTES&&!(a&(FILE_ATTRIBUTE_DIRECTORY|FILE_ATTRIBUTE_REPARSE_POINT)))DeleteFileW(p.c_str());};
 for(size_t i=0;i<s.jobs.size();++i)remove(stage/StageName(i,s.options.codec));remove(stage/L"concat.txt");remove(stage/L"compiled.mp4");return RemoveDirectoryW(stage.c_str())!=FALSE;
}
static void CompileBatch(CompileSpec s){
 fs::path stage,logs,segments;bool stageCreated=false,published=false,logsCreated=false;std::atomic_size_t cudaCount{0},cudaFallback{0},cpuDecodeCount{0};ULONGLONG encodeMs=0,probeMs=0,joinMs=0;
 try{
  auto id=s.runId;wchar_t base[32768]{};DWORD n=GetEnvironmentVariableW(L"LOCALAPPDATA",base,DWORD(std::size(base)));if(!n||n>=std::size(base))throw std::runtime_error("LOCALAPPDATA unavailable");logs=fs::path(base)/L"TrailCamEditor"/L"CompileLogs"/id;fs::create_directories(logs.parent_path());if(!fs::create_directory(logs))throw std::runtime_error("Compilation log folder already exists");logsCreated=true;
  WriteLog(logs/L"session.txt",s.session.empty()?L"(untitled)":s.session);
  WriteLog(logs/L"settings.txt",s.options.file+L"\n"+CompileEncoder(s.options.codec)+L" | "+RateText(s.options.rate)+L" | workers "+std::to_wstring(s.options.workers)+L" | fade ms "+std::to_wstring(s.options.fadeMs)+L" | opening/closing/dates/audio "+std::to_wstring(s.options.opening)+L"/"+std::to_wstring(s.options.closing)+L"/"+std::to_wstring(s.options.dates)+L"/"+std::to_wstring(s.options.audio)+L"\nSession: "+(s.session.empty()?L"(untitled)":s.session)+L"\nCompilation ID: "+id+L"\nDecoder: "+(s.options.cudaDecode?L"CUDA (CPU fallback)":L"CPU")+L"\nNVENC preset: "+CompilePreset(s.options.preset)+L" | TCE 1.0.6.0\nAudio channels: "+std::wstring(CompileAudioLayout(s.options.channels))+L"\nStarted local: "+CompileStamp()+L"\nDate transitions: "+DateFadeNote(s.dateRule,s.usedModified));
  segments=logs/L"Segments";if(!fs::create_directory(segments))throw std::runtime_error("Cannot create segment logs folder");
  auto outputFile=fs::path(s.options.file);stage=outputFile.parent_path()/(L".TCE-compile-"+RunId());if(!fs::create_directory(stage))throw std::runtime_error("Cannot create compilation staging folder");stageCreated=true;
  if(!RunProcess(s.ffmpeg,{L"-version"},logs/L"ffmpeg-version.txt",15000)||!RunProcess(s.ffprobe,{L"-version"},logs/L"ffprobe-version.txt",15000))throw std::runtime_error("FFmpeg or FFprobe could not start");
  // Probe each approved original once, before starting encodes.
  std::wstring prior;CompileMedia media;size_t paddedSegments=0;
  std::vector<DurationCorrection> corrections;
  // The dialog estimate is based on reviewed plans; recompute all cumulative
  // frame/sample positions after any automatic shortening of legacy plans.
  s.totalFrames=0;
  for(size_t i=0;i<s.jobs.size();++i){auto& j=s.jobs[i];if(Stopping())throw std::runtime_error("Canceled");
   try{
    if(!EqualFinger(j.finger,Finger(j.source)))throw std::runtime_error("Source changed since review");
    if(!SamePath(prior,j.source)){Detail(L"Probing "+j.name);media=CompileProbe(s,j.source,segments/(std::to_wstring(i+1)+L"-source.txt"));prior=j.source;}
    Ms limit=0;try{limit=LongVideoLimit(ReadSourceTiming(media),j.length);}catch(...){/* Existing validation below handles unsupported metadata. */}
    Ms oldLength=j.length,oldEnd=j.end;
    if(ConstrainCompileJob(j,limit)){
     if(corrections.empty()||!SamePath(corrections.back().source,j.source)){
      corrections.push_back({j.source,j.finger,oldLength,limit});
      WriteLog(logs/L"duration-warnings.txt",j.name+L" | legacy plan "+Seconds(oldLength)+L" s | usable video "+Seconds(limit)+L" s | automatically omitted non-video tail; explicit markers preserved");
     }
     if(oldEnd!=j.end)WriteLog(logs/L"duration-warnings.txt",j.name+L" | retained end "+Seconds(oldEnd)+L" -> "+Seconds(j.end)+L" s");
    }
    double pad=CheckCompileSourceDuration(media,j);j.hasAudio=!media.audio.empty();
    if(!media.video.empty()){auto it=media.video.front().find("pix_fmt");j.cudaEligible=it!=media.video.front().end()&&(it->second=="yuv420p"||it->second=="nv12");}
    j.frames=FrameCount(j.end-j.start);j.samples=FrameSamples(s.totalFrames+j.frames)-FrameSamples(s.totalFrames);j.durationUs=FrameUs(s.totalFrames+j.frames)-FrameUs(s.totalFrames);s.totalFrames+=j.frames;
    if(pad>0){++paddedSegments;WriteLog(logs/L"duration-warnings.txt",j.name+L" | plan "+Seconds(j.length)+L" s | video "+std::to_wstring(CDuration(media.video.front()))+L" s | retained end "+Seconds(j.end)+L" s | short last-frame padding requested: "+std::to_wstring(pad)+L" s (before frame rounding)");}
    WriteLog(logs/L"plan.tsv",StageName(i,s.options.codec)+L"\t"+j.source+L"\t"+Seconds(j.start)+L"\t"+Seconds(j.end)+L"\t"+std::to_wstring(j.frames)+L"\t"+std::to_wstring(j.samples)+L"\t"+std::to_wstring(j.fadeIn)+L"\t"+std::to_wstring(j.fadeOut));
   }catch(const std::exception& e){if(!Stopping()){std::string m=e.what();FailRender(j.name+L": "+std::wstring(m.begin(),m.end())+L"\nPlan duration: "+Seconds(j.length)+L" s | retained interval: "+Seconds(j.start)+L" - "+Seconds(j.end)+L" s");}throw;}
  }
  probeMs=GetTickCount64()-renderStarted;auto encodeStart=GetTickCount64();
  std::vector<std::string> configs(s.jobs.size());std::atomic_size_t next{0};auto worker=[&]{while(!Stopping()){size_t i=next.fetch_add(1);if(i>=s.jobs.size())break;auto& j=s.jobs[i];try{
    if(!EqualFinger(j.finger,Finger(j.source)))throw std::runtime_error("Source changed before encoding");Detail(L"Encoding "+j.name);auto file=stage/StageName(i,s.options.codec),log=segments/std::to_wstring(i+1);auto segmentStart=GetTickCount64();
    auto attempt=[&](bool cuda,const std::wstring& suffix){auto args=CompileEncodeArgs(s,j,file.wstring(),cuda);auto progress=fs::path(log.wstring()+suffix+L"-progress.txt");args.insert(args.begin(),{L"-progress",progress.wstring(),L"-stats_period",L"2"});std::wstring command=QuoteArg(s.ffmpeg);for(auto& arg:args)command+=L" "+QuoteArg(arg);WriteLog(log.wstring()+suffix+L"-command.txt",command);bool stalled=false;auto started=GetTickCount64();bool ok=RunProcess(s.ffmpeg,args,log.wstring()+suffix+L"-encode.txt",900000,false,progress,&stalled);WriteLog(log.wstring()+L"-timing.txt",std::wstring(cuda?L"CUDA":L"CPU")+L" | elapsed ms: "+std::to_wstring(GetTickCount64()-started)+L" | "+(ok?L"success":stalled?L"watchdog timeout (120 s without progress)":L"failed or canceled"));return ok;};
    bool cuda=s.options.cudaDecode&&j.cudaEligible;bool ok=attempt(cuda,L"");
    if(!ok&&cuda&&!Stopping()){
     ++cudaFallback;DWORD attr=GetFileAttributesW(file.c_str());if(attr!=INVALID_FILE_ATTRIBUTES){if((attr&(FILE_ATTRIBUTE_DIRECTORY|FILE_ATTRIBUTE_REPARSE_POINT))||!DeleteFileW(file.c_str()))throw std::runtime_error("Cannot remove failed CUDA intermediate");}else if(GetLastError()!=ERROR_FILE_NOT_FOUND)throw std::runtime_error("Cannot inspect failed CUDA intermediate");
     Detail(L"CUDA decode failed; retrying with CPU: "+j.name);cuda=false;ok=attempt(false,L"-cpu-retry");
    }
    if(!ok)throw std::runtime_error("NVENC failed or canceled; see segment logs (no codec fallback)");
    auto validationStart=GetTickCount64();VerifyCompileMedia(CompileProbe(s,file.wstring(),log.wstring()+L"-output.txt"),s.options.codec,j.frames,j.samples,false,s.options.channels);
    if(s.options.codec!=0)configs[i]=DecoderConfig(s,file,log.wstring()+L"-config.txt");if(!EqualFinger(j.finger,Finger(j.source)))throw std::runtime_error("Source changed during encoding");if(cuda)++cudaCount;else ++cpuDecodeCount;WriteLog(log.wstring()+L"-timing.txt",L"Validation ms: "+std::to_wstring(GetTickCount64()-validationStart));WriteLog(log.wstring()+L"-timing.txt",L"Total segment ms including validation: "+std::to_wstring(GetTickCount64()-segmentStart));++stagedCount;
   }catch(const std::exception& e){if(!Stopping()){std::string m=e.what();FailRender(j.name+L": "+std::wstring(m.begin(),m.end()));}break;}catch(...){FailRender(L"Unexpected compilation worker failure");break;}}};
  {std::vector<std::jthread> pool;for(int k=0;k<std::min<int>(s.options.workers,int(s.jobs.size()));++k)pool.emplace_back(worker);}
  encodeMs=GetTickCount64()-encodeStart;
  if(Stopping()||stagedCount!=s.jobs.size())throw std::runtime_error("Compilation stopped before joining");if(s.options.codec!=0)for(auto& c:configs)if(c.empty()||c!=configs.front())throw std::runtime_error("Incompatible segment decoder configuration; safe stream copy refused");
  auto manifest=stage/L"concat.txt";{std::ofstream f(manifest,std::ios::binary);f<<"ffconcat version 1.0\n";for(size_t i=0;i<s.jobs.size();++i)f<<"file '"<<Utf8(StageName(i,s.options.codec))<<"'\nduration "<<Utf8(DecimalUs(s.jobs[i].durationUs))<<"\n";f.close();if(!f)throw std::runtime_error("Could not write concatenation manifest");}
  auto final=stage/L"compiled.mp4";compilePhase=1;Detail(L"Joining video by stream copy; encoding continuous AAC audio...");auto args=CompileJoinArgs(s,manifest.wstring(),final.wstring());auto joinProgress=logs/L"concat-progress.txt";args.insert(args.begin(),{L"-progress",joinProgress.wstring(),L"-stats_period",L"2"});auto joinStart=GetTickCount64();if(!RunProcess(s.ffmpeg,args,logs/L"concat.txt",7200000))throw std::runtime_error("Compilation join failed or canceled");joinMs=GetTickCount64()-joinStart;
  compilePhase=2;Detail(L"Verifying compiled video...");VerifyCompileMedia(CompileProbe(s,final.wstring(),logs/L"final-probe.txt"),s.options.codec,s.totalFrames,FrameSamples(s.totalFrames),true,s.options.channels);
  for(auto& p:s.sources)if(!EqualFinger(p.second,Finger(p.first)))throw std::runtime_error("Source changed before publishing");
  if(Stopping())throw std::runtime_error("Canceled before publication");auto bytes=fs::file_size(final);auto report=L"Compiled "+std::to_wstring(s.jobs.size())+L" retained segments.\nExcluded recordings: "+std::to_wstring(s.excluded)+L"\nCodec: "+CompileEncoder(s.options.codec)+L" | Target: "+RateText(s.options.rate)+L"\nRuntime: "+Time((FrameUs(s.totalFrames)+500)/1000)+L" | Frames: "+std::to_wstring(s.totalFrames)+L"\nOutput size: "+std::to_wstring(double(bytes)/1e9)+L" GB\n\nOutput: "+s.options.file+L"\nLogs: "+logs.wstring()+L"\nOriginals untouched. No individual edited clips required.";
  report+=L"\nAudio: AAC 192 kbps | "+std::wstring(CompileAudioLayout(s.options.channels))+L" | 48 kHz\nNVENC preset: "+CompilePreset(s.options.preset)+L" | Workers: "+std::to_wstring(s.options.workers)+L"\nFades (opening/closing/dates/audio): "+std::to_wstring(s.options.opening)+L"/"+std::to_wstring(s.options.closing)+L"/"+std::to_wstring(s.options.dates)+L"/"+std::to_wstring(s.options.audio)+L" | "+std::to_wstring(s.options.fadeMs)+L" ms";
  report+=L"\nDecode mode requested: "+std::wstring(s.options.cudaDecode?L"CUDA":L"CPU")+L" | CUDA segments: "+std::to_wstring(cudaCount.load())+L" | CPU segments: "+std::to_wstring(cpuDecodeCount.load())+L" | CUDA retries: "+std::to_wstring(cudaFallback.load())+L"\nPreflight: "+Time(Ms(probeMs))+L" | Encode + validation: "+Time(Ms(encodeMs))+L" | Join: "+Time(Ms(joinMs));
  if(!corrections.empty())report+=L"\nNon-video tails automatically omitted: "+std::to_wstring(corrections.size())+L" recording(s). See duration-warnings.txt.";
  if(paddedSegments)report+=L"\nShort video-tail padding: "+std::to_wstring(paddedSegments)+L" segment(s). See duration-warnings.txt.";
  publishing=true;compilePhase=3;if(Stopping())throw std::runtime_error("Canceled before publication");Detail(L"Publishing verified MP4...");if(!MoveFileExW(final.c_str(),outputFile.c_str(),0))throw std::runtime_error("Publication failed; existing files were not overwritten");published=true;publishedCount=1;completedDurationCorrections=std::move(corrections);
  {std::lock_guard<std::mutex> lock(renderMutex);renderResult=report;}
  if(!CleanCompileStage(stage,s)){std::lock_guard<std::mutex> lock(renderMutex);renderResult+=L"\nStaging cleanup incomplete: "+stage.wstring();}
 }catch(const std::exception& e){bool canceled=stopRender.load()&&!renderFailed.load()&&!published;bool cleaned=false;if(canceled&&stageCreated)try{cleaned=CleanCompileStage(stage,s);}catch(...){}std::string m=e.what();std::lock_guard<std::mutex> lock(renderMutex);if(!published){if(renderResult.empty())renderResult=canceled?L"Compilation canceled.":std::wstring(m.begin(),m.end());renderResult+=L"\nNo compiled output published. Originals untouched.";if(stageCreated)renderResult+=cleaned?L"\nTemporary files removed.":L"\nStaging retained: "+stage.wstring();renderFailed=true;}else renderResult+=L"\nOutput published; post-publication warning: "+std::wstring(m.begin(),m.end());if(logsCreated)renderResult+=L"\nLogs: "+logs.wstring();}
 catch(...){if(!published)FailRender(L"Unexpected compilation error; originals untouched. Inspect staging and logs.");else {std::lock_guard<std::mutex> lock(renderMutex);renderResult+=L"\nOutput published; unexpected cleanup warning.";}}
 if(logsCreated){try{std::lock_guard<std::mutex> lock(renderMutex);auto state=published?L"SUCCESS":stopRender.load()&&!renderFailed.load()?L"CANCELED":L"FAILED";
  // The failure path sets renderFailed even for a user cancellation; use the explicit report too.
  if(!published&&renderResult.rfind(L"Compilation canceled.",0)==0)state=L"CANCELED";
  WriteLog(logs/L"summary.txt",L"Status: "+std::wstring(state)+L"\nSession: "+(s.session.empty()?L"(untitled)":s.session)+L"\nCompilation ID: "+s.runId+L"\nRequested output: "+s.options.file+L"\n"+renderResult+L"\nElapsed: "+Time(Ms(GetTickCount64()-renderStarted))+L"\nCompleted local: "+CompileStamp());
 }catch(...){std::lock_guard<std::mutex> lock(renderMutex);renderResult+=L"\nWarning: summary log could not be written.";}}
 renderDone=true;
}

// Native common-control tooltips. Explicit message relay avoids dependency on
// automatic subclass hooks; string literals remain valid for the window lifetime.
static void AddTip(HWND control,const wchar_t* text){
 if(!tooltips||!control)return;
 TOOLINFOW ti{};ti.cbSize=sizeof(ti);ti.uFlags=TTF_IDISHWND;
 ti.hwnd=mainWnd;ti.uId=reinterpret_cast<UINT_PTR>(control);ti.lpszText=const_cast<LPWSTR>(text);
 LRESULT ok=SendMessageW(tooltips,TTM_ADDTOOLW,0,reinterpret_cast<LPARAM>(&ti));
 // Legacy common-controls implementations can reject the newest TOOLINFO size.
 if(!ok){ti.cbSize=static_cast<UINT>(offsetof(TOOLINFOW,lParam)+sizeof(ti.lParam));ok=SendMessageW(tooltips,TTM_ADDTOOLW,0,reinterpret_cast<LPARAM>(&ti));}
 if(!ok){ti.cbSize=static_cast<UINT>(offsetof(TOOLINFOW,lParam));ok=SendMessageW(tooltips,TTM_ADDTOOLW,0,reinterpret_cast<LPARAM>(&ti));}
 if(ok)++tipsRegistered;
 else OutputDebugStringW((std::wstring(L"TrailCam Editor: tooltip registration failed: ")+text+L"\n").c_str());
}
// Reuse the existing themed queue tool. In particular, never use the active
// recording, selection or caret as a substitute for the row under the mouse.
static constexpr wchar_t QueueHelp[]=L"Click to play a clip. Drag, Shift+click or Ctrl+click to select for removal. Ctrl+A selects all when the queue has focus. Edits apply only to the active clip.";
static constexpr int QueueGripWidth=16;
static constexpr int TipWidth=360;
static int QueueRowAt(POINT pt){
 RECT client{},row{};
 if(!GetClientRect(queue,&client)||!PtInRect(&client,pt))return -1;
 // LB_ITEMFROMPOINT can return the nearest row for empty space below it.
 auto hit=SendMessageW(queue,LB_ITEMFROMPOINT,0,MAKELPARAM(pt.x,pt.y));
 const int i=LOWORD(hit);
 if(HIWORD(hit)||size_t(i)>=paths.size()||size_t(i)>=plans.size())return -1;
 if(SendMessageW(queue,LB_GETITEMRECT,i,reinterpret_cast<LPARAM>(&row))==LB_ERR||!PtInRect(&row,pt))return -1;
 return i;
}
// Native word wrapping alone cannot break a long run of underscores or
// digits. Fit lines to the tooltip font, preserving every filename character.
static std::wstring WrapQueueName(const std::wstring& name){
 auto dc=GetDC(tooltips);
 auto tipFont=reinterpret_cast<HFONT>(SendMessageW(tooltips,WM_GETFONT,0,0));
 auto old=dc&&tipFont?SelectObject(dc,tipFont):nullptr;
 std::wstring result;
 for(size_t pos=0;pos<name.size();){
  const size_t remaining=name.size()-pos;
  int fit=0;SIZE size{};
  if(!dc||!GetTextExtentExPointW(dc,name.c_str()+pos,int(remaining),TipWidth-24,&fit,nullptr,&size)||fit<=0)
   fit=int(std::min<size_t>(remaining,32));
  size_t end=pos+size_t(fit);
  if(end<name.size()){
   // Prefer a separator toward the end of the line. Keep .mp4 together.
   if(remaining>4&&end>name.size()-4)end=name.size()-4;
   auto sep=name.find_last_of(L"_- ",end-1);
   if(sep!=std::wstring::npos&&sep>=pos+size_t(fit)/2)end=sep+1;
   if(name[end]>=0xdc00&&name[end]<=0xdfff&&name[end-1]>=0xd800&&name[end-1]<=0xdbff){
    if(end-pos>1)--end;else ++end;
   }
  }
  if(pos)result+=L"\r\n";
  result.append(name,pos,end-pos);
  pos=end;
 }
 if(old)SelectObject(dc,old);
 if(dc)ReleaseDC(tooltips,dc);
 return result;
}
static void UpdateQueueTip(POINT pt){
 const int row=QueueRowAt(pt);
 const bool grip=row>=0&&queueMode==ordering::Mode::Manual&&pt.x<QueueGripWidth;
 const auto state=row<0?EditPlan::State::Pending:plans[row].state;
 // Store the path by value. Rows can be replaced or reordered in place.
 static int last=-2;
 static bool wasGrip=false;
 static EditPlan::State previous{};
 static std::wstring path,text;
 if(row==last&&grip==wasGrip&&state==previous&&(row<0||path==paths[row]))return;
 last=row;wasGrip=grip;previous=state;
 if(row<0)path.clear();else path=paths[row];
 std::wstring next;
 if(row<0)next=QueueHelp;
 else if(grip)next=L"Drag to reorder recording.";
 else{
  next=WrapQueueName(Name(path))+L"\r\nStatus: ";
  next+=state==EditPlan::State::Approved?L"Approved":
        state==EditPlan::State::Excluded?L"Excluded":L"Pending";
 }
 if(next==text)return;
 text.swap(next); // Keep old and new storage alive through the synchronous update.
 TOOLINFOW ti{};ti.cbSize=sizeof(ti);ti.uFlags=TTF_IDISHWND;
 ti.hwnd=mainWnd;ti.uId=reinterpret_cast<UINT_PTR>(queue);ti.lpszText=text.data();
 SendMessageW(tooltips,TTM_UPDATETIPTEXTW,0,reinterpret_cast<LPARAM>(&ti));
}
// Scrolling can replace the hovered row without a WM_MOUSEMOVE.
static void RefreshQueueTip(){
 if(!tooltips||!queue||GetCapture()||!IsWindowEnabled(queue))return;
 POINT pt{};
 if(GetCursorPos(&pt)&&WindowFromPoint(pt)==queue&&ScreenToClient(queue,&pt))UpdateQueueTip(pt);
}
static void InitTips(){
 tipsRegistered=0;
 tooltips=CreateWindowExW(WS_EX_TOPMOST,TOOLTIPS_CLASSW,nullptr,WS_POPUP|TTS_ALWAYSTIP|TTS_NOPREFIX,
  CW_USEDEFAULT,CW_USEDEFAULT,CW_USEDEFAULT,CW_USEDEFAULT,mainWnd,nullptr,inst,nullptr);
 if(!tooltips){OutputDebugStringW(L"TrailCam Editor: tooltip window creation failed.\n");return;}
 SetWindowPos(tooltips,HWND_TOPMOST,0,0,0,0,SWP_NOMOVE|SWP_NOSIZE|SWP_NOACTIVATE);
 SendMessageW(tooltips,TTM_SETMAXTIPWIDTH,0,TipWidth);
 SendMessageW(tooltips,TTM_SETDELAYTIME,TTDT_INITIAL,MAKELPARAM(400,0));
 SendMessageW(tooltips,TTM_SETDELAYTIME,TTDT_RESHOW,MAKELPARAM(100,0));
 SendMessageW(tooltips,TTM_SETDELAYTIME,TTDT_AUTOPOP,MAKELPARAM(7000,0));
 AddTip(filesBtn,L"Select MP4 recordings. Shift-click selects a range; Ctrl-click selects individual files.");
 AddTip(outBtn,L"Choose the destination folder for edited recordings.");
 AddTip(vlcBtn,L"Locate the 64-bit VLC 3.x installation. A different installation takes effect on restart if VLC is already loaded.");
 AddTip(vlcStatus,L"Green check: VLC initialized. Yellow question mark: VLC unavailable; select its folder.");
 AddTip(prevBtn,L"Previous recording (Ctrl+Left Arrow)");
 AddTip(nextBtn,L"Next recording (Ctrl+Right Arrow)");
 AddTip(playBtn,L"Play / pause (Space)");
 AddTip(backBtn,L"Seek backward 1 second (Left Arrow)");
 AddTip(fwdBtn,L"Seek forward 1 second (Right Arrow)");
 AddTip(muteBtn,L"Mute / unmute playback audio (M).");
 AddTip(timeline,L"Click or drag to scrub. Left/Right Arrow: seek 1 second. Space: play/pause.");
 AddTip(queue,QueueHelp);
 AddTip(queueAddBtn,L"Add MP4 recordings using the current sort. Manual mode appends new recordings. Duplicate paths are skipped.");
 AddTip(orderButtons[0],ordering::SortTip(queueMode,ordering::Mode::Name));
 AddTip(orderButtons[1],ordering::SortTip(queueMode,ordering::Mode::Date));
 AddTip(orderButtons[2],L"Manual order. Drag the left grip or use the arrows to move selected recordings.");
 AddTip(orderButtons[3],L"Move selected recordings up (Alt+Up in Manual mode).");
 AddTip(orderButtons[4],L"Move selected recordings down (Alt+Down in Manual mode).");
 AddTip(queueRemoveBtn,L"Remove selected recordings and their edits from this session. Originals and output videos stay on disk.");
 AddTip(arriveBtn,L"Mark arrival (A). Keep the configured buffer before the current position.");
 AddTip(departBtn,L"Mark departure (D). Keep the configured buffer after the current position.");
 AddTip(gapStartBtn,L"Mark or adjust the start of the selected animal-free gap (I).");
 AddTip(gapEndBtn,L"Mark or adjust the end of the selected animal-free gap (O).");
 AddTip(newGapBtn,L"Start another independent gap (G).");
 AddTip(resetBtn,L"Reset all cuts and gaps to a full recording (R).");
 AddTip(acceptBtn,L"Accept the current plan and advance (Enter).");
 AddTip(excludeBtn,L"Exclude from output and advance (X). Original is untouched.");
 AddTip(undoBtn,L"Reopen the active recording. Keep its draft edits.");
 AddTip(historyUndoBtn,L"Undo (Ctrl+Z)");
 AddTip(historyRedoBtn,L"Redo (Ctrl+Y)");
 AddTip(bufferBox,L"Select the pre/post activity buffer for this recording and the default for untouched recordings. Saved edits retain their own buffer.");
 AddTip(gapBox,L"Select an existing gap to adjust either boundary, or New gap to start another.");
 AddTip(removeGapBtn,L"Remove only the selected gap, preserving all other edits.");
 AddTip(ffBtn,L"Locate the folder containing ffmpeg.exe and ffprobe.exe.");
 AddTip(ffStatus,L"Green check: both executables found. Yellow question mark: locate the folder. Runtime checked during finalization.");
 AddTip(workersBox,L"Number of simultaneous output jobs. Two is recommended initially.");
 AddTip(encoderBox,L"NVIDIA NVENC with automatic CPU fallback, or CPU-only encoding.");
 AddTip(qualityBox,L"Match source targets each clip's own average video bitrate (6 Mbps if unavailable). Fixed or custom targets may exceed source. VBR results vary.");
 AddTip(customBox,L"Custom average video bitrate in Mbps, 0.1 to 100, up to three decimal places. Example: 5.4. Used only with Custom.");
 AddTip(sourceLabel,L"Video bitrate of the first selected recording, excluding audio. Other source clips may differ.");
 AddTip(compileBtn,L"Compile approved MP4s in batch queue order. Any filename is supported. No individual finalization required.");
 AddTip(finalizeBtn,L"Finalize all approved recordings in the selected output folder. Originals stay untouched.");
 AddTip(cancelBtn,L"Cancel before publishing. Temporary files from this run are removed when possible; logs remain.");
 AddTip(sessionNewBtn,L"Start a new empty session (Ctrl+N). Prompts to save changes.");
 AddTip(sessionOpenBtn,L"Open a saved .tce session and verify original files (Ctrl+O).");
 AddTip(sessionSaveBtn,L"Save editing decisions and settings to a .tce project (Ctrl+S).");
 AddTip(statsBtn,L"View approved runtime, progress toward 35-40 minutes, review time and last individual finalization statistics. Compilation has its own report.");
 AddTip(openOutputBtn,L"Open the selected output folder in Windows Explorer.");
 AddTip(frameBackBtn,L"Seek backward approximately one video frame (comma). Uses source FPS when available.");
 AddTip(frameForwardBtn,L"Seek forward approximately one video frame (period). Uses source FPS when available.");
 SendMessageW(tooltips,TTM_ACTIVATE,TRUE,0);
 tipsRegistered=static_cast<int>(SendMessageW(tooltips,TTM_GETTOOLCOUNT,0,0));
}
static std::wstring TipStatus(){return L" | Tooltips: "+std::to_wstring(tipsRegistered)+L"/"+std::to_wstring(EXPECTED_TIPS)+(tipsRegistered==EXPECTED_TIPS?L" ready":L" registered (incomplete)");}
static void RelayTipMessage(MSG& msg){
 if(!tooltips||!msg.hwnd||GetAncestor(msg.hwnd,GA_ROOT)!=mainWnd)return;
 if(msg.hwnd==queue){
  if(msg.message==WM_MOUSEMOVE){
   if(GetCapture()||(msg.wParam&(MK_LBUTTON|MK_RBUTTON|MK_MBUTTON)))return;
   UpdateQueueTip({short(LOWORD(msg.lParam)),short(HIWORD(msg.lParam))});
  }else if(msg.message==WM_NCMOUSEMOVE||msg.message==WM_LBUTTONDBLCLK){
   SendMessageW(tooltips,TTM_POP,0,0);return;
  }
 }
 switch(msg.message){
 case WM_MOUSEMOVE:case WM_NCMOUSEMOVE:
 case WM_LBUTTONDOWN:case WM_LBUTTONUP:case WM_RBUTTONDOWN:case WM_RBUTTONUP:
 case WM_MBUTTONDOWN:case WM_MBUTTONUP:
  SendMessageW(tooltips,TTM_RELAYEVENT,0,reinterpret_cast<LPARAM>(&msg));break;
 case WM_KEYDOWN:case WM_SYSKEYDOWN:
  SendMessageW(tooltips,TTM_POP,0,0);break;
 }
}
// Only log exceptional playback events. No video data is written.
static void LogSeekIssue(const wchar_t* reason,int state,Ms actual,ULONGLONG elapsed){
 try{
  wchar_t base[32768]{};DWORD n=GetEnvironmentVariableW(L"LOCALAPPDATA",base,DWORD(sizeof(base)/sizeof(base[0])));
  if(!n||n>=sizeof(base)/sizeof(base[0]))return;
  auto dir=fs::path(base)/L"TrailCamEditor";std::error_code ec;fs::create_directories(dir,ec);if(ec)return;
  auto path=dir/L"Playback.log";
  SYSTEMTIME st{};GetLocalTime(&st);wchar_t stamp[80]{};
  swprintf_s(stamp,L"%04u-%02u-%02u %02u:%02u:%02u.%03u",unsigned(st.wYear),unsigned(st.wMonth),unsigned(st.wDay),unsigned(st.wHour),unsigned(st.wMinute),unsigned(st.wSecond),unsigned(st.wMilliseconds));
  std::wstring line=std::wstring(stamp)+L" | 1.0.6.0 | "+reason+L" | clip="+(current>=0&&current<int(paths.size())?Name(paths[current]):L"(none)")+L" | state="+std::to_wstring(state)+L" | requested_ms="+std::to_wstring(wanted)+L" | actual_ms="+std::to_wstring(actual)+L" | phase_elapsed_ms="+std::to_wstring(elapsed)+L"\r\n";
  auto bytes=Utf8(line);if(bytes.empty())return;
  HANDLE f=CreateFileW(path.c_str(),FILE_APPEND_DATA,FILE_SHARE_READ|FILE_SHARE_WRITE,nullptr,OPEN_ALWAYS,FILE_ATTRIBUTE_NORMAL,nullptr);
  if(f!=INVALID_HANDLE_VALUE){DWORD wrote=0;WriteFile(f,bytes.data(),DWORD(bytes.size()),&wrote,nullptr);CloseHandle(f);}
 }catch(...){/* Diagnostics must not interrupt playback. */}
}
static std::vector<std::wstring> Pick(bool folders,const std::wstring& initial,const wchar_t* title){
 std::vector<std::wstring> result; ComPtr<IFileOpenDialog> dlg; if(FAILED(CoCreateInstance(CLSID_FileOpenDialog,nullptr,CLSCTX_INPROC_SERVER,IID_PPV_ARGS(&dlg))))return result;
 FILEOPENDIALOGOPTIONS opt{};dlg->GetOptions(&opt);dlg->SetOptions(opt|FOS_FORCEFILESYSTEM|FOS_PATHMUSTEXIST|FOS_NOCHANGEDIR|(folders?FOS_PICKFOLDERS:FOS_ALLOWMULTISELECT|FOS_FILEMUSTEXIST));dlg->SetTitle(title);
 if(!folders){COMDLG_FILTERSPEC spec[]={{L"Trail camera videos (*.mp4)",L"*.mp4"}};dlg->SetFileTypes(1,spec);}
 if(!initial.empty()){ComPtr<IShellItem> item;if(SUCCEEDED(SHCreateItemFromParsingName(initial.c_str(),nullptr,IID_PPV_ARGS(&item))))dlg->SetFolder(item.Get());}
 if(FAILED(dlg->Show(mainWnd)))return result;
 if(folders){ComPtr<IShellItem> item;PWSTR p=nullptr;if(SUCCEEDED(dlg->GetResult(&item))&&SUCCEEDED(item->GetDisplayName(SIGDN_FILESYSPATH,&p))){result.emplace_back(p);CoTaskMemFree(p);}}
 else {ComPtr<IShellItemArray> items;if(SUCCEEDED(dlg->GetResults(&items))){DWORD count=0;items->GetCount(&count);for(DWORD i=0;i<count;i++){ComPtr<IShellItem> item;PWSTR p=nullptr;if(SUCCEEDED(items->GetItemAt(i,&item))&&SUCCEEDED(item->GetDisplayName(SIGDN_FILESYSPATH,&p))){std::wstring s=p;CoTaskMemFree(p);if(CompareStringOrdinal(fs::path(s).extension().c_str(),-1,L".mp4",-1,TRUE)==CSTR_EQUAL)result.push_back(std::move(s));}}}}
 return result;
}
static void RefreshClock(){static Ms oldPos=-1,oldLen=-1;if(oldPos==position&&oldLen==duration)return;oldPos=position;oldLen=duration;Text(clockLabel,Time(position)+L" / "+Time(duration));InvalidateRect(timeline,nullptr,FALSE);}
static EditPlan* Plan(){return current>=0&&current<int(plans.size())?&plans[current]:nullptr;}

static void RefreshStatsLabel();
// The list selection is transient. Only current identifies the preview and edit plan.
static int QueueCount(){return queue?int(SendMessageW(queue,LB_GETSELCOUNT,0,0)):0;}
static int queueReviewed=0;
static void UpdateOrderButtons(){
 static ordering::Mode last=ordering::Mode::Name;
 if(tooltips&&queueMode!=last){
  for(int i=0;i<2;++i){
   TOOLINFOW ti{};ti.cbSize=sizeof(ti);ti.uFlags=TTF_IDISHWND;
   ti.hwnd=mainWnd;ti.uId=reinterpret_cast<UINT_PTR>(orderButtons[i]);
   ti.lpszText=const_cast<wchar_t*>(ordering::SortTip(queueMode,ordering::Mode(i)));
   SendMessageW(tooltips,TTM_UPDATETIPTEXTW,0,reinterpret_cast<LPARAM>(&ti));
  }
  last=queueMode;
 }
 for(int i=0;i<5;++i)if(orderButtons[i]){
  bool enabled=!rendering&&!paths.empty()&&(i<3||(queueMode==ordering::Mode::Manual&&QueueCount()>0));
  EnableWindow(orderButtons[i],enabled);
  InvalidateRect(orderButtons[i],nullptr,FALSE);
 }
}
static void UpdateQueueHeading(){
 if(!queueLabel||!queue)return;
 const int count=QueueCount();
 const auto summary=std::to_wstring(queueReviewed)+L" / "+std::to_wstring(plans.size())+L" reviewed";
 std::wstring label=L"Batch queue - "+summary;
 if(count!=1||(!paths.empty()&&SendMessageW(queue,LB_GETSEL,current,0)<=0)){
  if(!paths.empty()){
   auto selected=std::to_wstring(std::max(0,count))+L" selected";
   label+=L" | "+selected;
   RECT r{};GetClientRect(queueLabel,&r);
   if(auto dc=GetDC(queueLabel)){
    auto old=SelectObject(dc,font);SIZE size{};
    GetTextExtentPoint32W(dc,label.c_str(),int(label.size()),&size);
    if(size.cx>r.right)label=selected+L" | "+summary;
    SelectObject(dc,old);ReleaseDC(queueLabel,dc);
   }
  }
 }
 Text(queueLabel,label);UpdateOrderButtons();
 if(queueRemoveBtn)EnableWindow(queueRemoveBtn,!rendering&&count>0&&current>=0&&current<int(paths.size()));
}
static void RefreshPlan(){
 auto p=Plan();queueReviewed=0;
 for(auto& v:plans)if(v.state!=EditPlan::State::Pending)++queueReviewed;
 UpdateQueueHeading();
 SendMessageW(bufferBox,CB_SETCURSEL,p?int(p->buffer/1000):int(defaultGapBuffer/1000),0);
 if(SendMessageW(gapBox,CB_GETCOUNT,0,0)!=LRESULT(1+(p?p->gaps.size():0))){SendMessageW(gapBox,CB_RESETCONTENT,0,0);SendMessageW(gapBox,CB_ADDSTRING,0,reinterpret_cast<LPARAM>(L"New gap"));if(p)for(size_t i=0;i<p->gaps.size();++i){auto label=L"Gap "+std::to_wstring(i+1);SendMessageW(gapBox,CB_ADDSTRING,0,reinterpret_cast<LPARAM>(label.c_str()));}}
 SendMessageW(gapBox,CB_SETCURSEL,p?p->active+1:0,0);
 std::wstring label=L"No editing plan";
 if(p&&p->length>0){auto state=p->state==EditPlan::State::Excluded?L"Excluded":p->state==EditPlan::State::Approved?L"Approved":L"Pending";label=std::wstring(state)+L" | Keep "+Time(p->state==EditPlan::State::Excluded?0:p->Kept())+L" | Omit "+Time(p->state==EditPlan::State::Excluded?p->length:p->length-p->Kept())+L" | "+std::to_wstring(p->state==EditPlan::State::Excluded?0:p->Segments().size())+L" segment(s)";if(p->pending>=0)label+=L" | Gap start: "+Time(p->pending);if(clipVideoLimited)label+=L" | Video duration limited";}
 Text(planLabel,label);RefreshStatsLabel();RefreshQueueTip();InvalidateRect(queue,nullptr,FALSE);InvalidateRect(timeline,nullptr,FALSE);
}
static void RefreshFF(){std::error_code ec;ffFound=!ffDir.empty()&&fs::is_regular_file(fs::path(ffDir)/L"ffmpeg.exe",ec)&&fs::is_regular_file(fs::path(ffDir)/L"ffprobe.exe",ec);Text(ffStatus,ffFound?L"FFmpeg and FFprobe found":L"FFmpeg or FFprobe missing");InvalidateRect(ffStatus,nullptr,TRUE);}
// A completed session can be finalized again to a new destination; collision checks remain mandatory.
static bool ReadyToFinalize(){return !rendering&&ValidQuality()&&ffFound&&!output.empty()&&!plans.empty()&&fingerprints.size()==plans.size()&&std::all_of(plans.begin(),plans.end(),[](const auto& p){return p.state==EditPlan::State::Excluded||(p.state==EditPlan::State::Approved&&p.length>0&&p.pending<0&&!p.Segments().empty());});}
static bool ReadyToCompile(){return !rendering&&ffFound&&!plans.empty()&&paths.size()==plans.size()&&fingerprints.size()==plans.size()&&std::any_of(plans.begin(),plans.end(),[](const auto& p){return p.state==EditPlan::State::Approved;})&&std::all_of(plans.begin(),plans.end(),[](const auto& p){return p.state==EditPlan::State::Excluded||(p.state==EditPlan::State::Approved&&p.length>0&&p.pending<0&&!p.Segments().empty());});}
static void UpdateEditActions(){
 if(!historyUndoBtn||!historyRedoBtn)return;
 auto menu=GetSubMenu(GetMenu(mainWnd),1);
 static std::wstring last[2];
 static wchar_t tips[2][100]{};
 for(int i=0;i<2;++i){
  const bool redo=i!=0;
  const auto button=redo?historyRedoBtn:historyUndoBtn;
  const auto id=redo?ID_EDIT_REDO:ID_EDIT_UNDO;
  const auto label=editHistory.Label(redo);
  const bool enabled=!rendering&&editHistory.Peek(redo);
  if(bool(IsWindowEnabled(button))!=enabled)EnableWindow(button,enabled);
  if(menu)EnableMenuItem(menu,id,MF_BYCOMMAND|(enabled?MF_ENABLED:MF_GRAYED));
  if(last[i]==label||!menu)continue;
  last[i]=label;
  // The light menu uses native strings. Dark popups read the caption from
  // EditorMenus' owner-draw table and must remeasure when it changes.
  const auto caption=L"&"+label+(redo?L"\tCtrl+Y":L"\tCtrl+Z");
  MENUITEMINFOW info{};info.cbSize=sizeof(info);info.fMask=MIIM_DATA|MIIM_FTYPE;
  if(GetMenuItemInfoW(menu,id,FALSE,&info)){
   if(info.fType&MFT_OWNERDRAW){
    if(editorMenus::Find(info.dwItemData))editorMenus::items[info.dwItemData-1].label=caption;
   }else{
    info.fMask=MIIM_STRING;info.dwTypeData=const_cast<wchar_t*>(caption.c_str());
   }
   SetMenuItemInfoW(menu,id,FALSE,&info);
  }
  // Use stable buffers even on common-controls versions that retain a pointer.
  if(!tooltips)continue;
  auto tip=label+(redo?L" (Ctrl+Y)":L" (Ctrl+Z)");
  wcscpy_s(tips[i],std::size(tips[i]),tip.c_str());
  TOOLINFOW ti{};ti.cbSize=sizeof(ti);ti.uFlags=TTF_IDISHWND;
  ti.hwnd=mainWnd;ti.uId=reinterpret_cast<UINT_PTR>(button);ti.lpszText=tips[i];
  SendMessageW(tooltips,TTM_UPDATETIPTEXTW,0,reinterpret_cast<LPARAM>(&ti));
 }
}
static void Enable(){
 UpdateEditActions();UpdateOrderButtons();
 if(compileBtn)EnableWindow(compileBtn,ReadyToCompile());
 if(queueAddBtn)EnableWindow(queueAddBtn,!rendering);if(queueRemoveBtn)EnableWindow(queueRemoveBtn,!rendering&&QueueCount()>0&&current>=0&&current<int(paths.size()));
 if(openOutputBtn)EnableWindow(openOutputBtn,!rendering&&!output.empty());if(frameBackBtn)EnableWindow(frameBackBtn,!rendering&&haveClip&&!opening&&seekable);if(frameForwardBtn)EnableWindow(frameForwardBtn,!rendering&&haveClip&&!opening&&seekable);if(statsBtn)EnableWindow(statsBtn,!rendering&&!paths.empty());if(recentMenu)EnableMenuItem(fileMenu,5,MF_BYPOSITION|(rendering?MF_GRAYED:MF_ENABLED));
 for(HWND b:{sessionNewBtn,sessionOpenBtn})if(b)EnableWindow(b,!rendering);
 if(sessionSaveBtn)EnableWindow(sessionSaveBtn,!rendering&&!paths.empty());
 if(fileMenu){EnableMenuItem(fileMenu,ID_SESSION_REPORT,MF_BYCOMMAND|((rendering||lastRenderReport.empty())?MF_GRAYED:MF_ENABLED));for(auto id:{ID_SESSION_NEW,ID_SESSION_OPEN})EnableMenuItem(fileMenu,id,MF_BYCOMMAND|(rendering?MF_GRAYED:MF_ENABLED));for(auto id:{ID_SESSION_SAVE,ID_SESSION_SAVEAS})EnableMenuItem(fileMenu,id,MF_BYCOMMAND|((rendering||paths.empty())?MF_GRAYED:MF_ENABLED));}
 if(rendering){for(HWND b:{filesBtn,outBtn,vlcBtn,ffBtn,queue,prevBtn,nextBtn,playBtn,backBtn,fwdBtn,timeline,muteBtn,arriveBtn,departBtn,gapStartBtn,gapEndBtn,newGapBtn,resetBtn,bufferBox,gapBox,excludeBtn,acceptBtn,undoBtn,removeGapBtn,workersBox,encoderBox,qualityBox,customBox,finalizeBtn})EnableWindow(b,FALSE);EnableWindow(cancelBtn,!publishing.load()&&!Stopping());return;}for(HWND b:{filesBtn,outBtn,vlcBtn,ffBtn,queue,workersBox,encoderBox,qualityBox})EnableWindow(b,TRUE);EnableWindow(customBox,QualityChoice()==CUSTOM_QUALITY);EnableWindow(finalizeBtn,ReadyToFinalize());EnableWindow(cancelBtn,FALSE);bool ready=haveClip&&!opening&&duration>0;EnableWindow(prevBtn,current>0);EnableWindow(nextBtn,current>=0&&current+1<int(paths.size()));EnableWindow(playBtn,ready);EnableWindow(backBtn,ready&&seekable);EnableWindow(fwdBtn,ready&&seekable);EnableWindow(timeline,ready&&seekable);EnableWindow(muteBtn,vlc.player!=nullptr);auto p=Plan();bool edit=ready&&seekable&&p&&p->length==duration;for(HWND b:{arriveBtn,departBtn,gapStartBtn,gapEndBtn,newGapBtn,resetBtn,bufferBox,gapBox,excludeBtn})EnableWindow(b,edit);EnableWindow(acceptBtn,edit&&!p->Segments().empty()&&p->pending<0);EnableWindow(undoBtn,p&&p->state!=EditPlan::State::Pending);EnableWindow(removeGapBtn,edit&&p->active>=0&&p->active<int(p->gaps.size()));}
static void CenterQueue(){if(current<0)return;SendMessageW(queue,LB_SETSEL,FALSE,-1);
 SendMessageW(queue,LB_SETSEL,TRUE,current);
 SendMessageW(queue,LB_SETCARETINDEX,current,FALSE);
 SendMessageW(queue,LB_SETANCHORINDEX,current,0);
 RECT r{};GetClientRect(queue,&r);LRESULT h=SendMessageW(queue,LB_GETITEMHEIGHT,0,0);if(h>0){int visible=std::max(1,int((r.bottom-r.top)/h));int top=std::clamp(current-visible/2,0,std::max(0,int(paths.size())-visible));SendMessageW(queue,LB_SETTOPINDEX,top,0);}}
static bool InitVlc(bool choose){
 std::vector<std::wstring> options; if(choose){auto v=Pick(true,vlcDir,L"Select the 64-bit VLC 3.x installation folder");if(v.empty())return false;options=v;}else{if(!vlcDir.empty())options.push_back(vlcDir);auto base=KnownFolder(FOLDERID_ProgramFiles);if(!base.empty())options.push_back((fs::path(base)/L"VideoLAN"/L"VLC").wstring());}
 std::wstring error=L"VLC installation not found.";for(auto& p:options){try{if(vlc.Open(p,video,error)){vlcDir=p;SavePref(L"VlcDir",p);Status(L"VLC 3.x ready: "+vlcDir+(ffFound?L" | FFmpeg found":L" | FFmpeg missing")+TipStatus());RefreshVlcStatus();Enable();return true;}}catch(const std::exception&){error=L"Unable to access VLC installation.";}}
 Status(error+L" Use VLC folder... to select its installation."+TipStatus());RefreshVlcStatus();Enable();return false;
}
static void LoadClip(int index,Ms resume=0,bool applyDefault=true){if(index<0||index>=int(paths.size()))return;if(current>=0&&current!=index)MarkSessionDirty();current=index;if(applyDefault&&ApplyDefaultGapBuffer(plans[index],defaultGapBuffer))MarkSessionDirty();CenterQueue();Text(clipLabel,std::to_wstring(index+1)+L" / "+std::to_wstring(paths.size())+L"   "+Name(paths[index]));
 clipVideoLimited=false;RefreshPlan();ResetScrub();if(GetCapture()==timeline)ReleaseCapture();duration=position=wanted=0;restartSeek=-1;opening=seekable=initialPause=haveClip=clipVideoLimited=false;Text(playBtn,L"Play");RefreshClock();
 if(!vlc.player){restartSeek=resume;Status(L"Select your VLC installation folder to enable playback.");Enable();return;}
 vlc.libvlc_audio_set_mute(vlc.player,1); if(!vlc.Load(paths[index])){Status(L"Playback could not start for this recording.");Enable();return;}opening=true;haveClip=true;openedAt=GetTickCount64();if(resume>0)restartSeek=resume;Status(L"Opening recording...");Enable();
}
// Let the native extended-selection list manage the anchor, drag and auto-scroll.
// Never open intermediate clips while the mouse is down.
static bool queueGesture=false;
static bool queueModified=false;
static void QueueSelectionChanged(bool preview){
 if(rendering)return;
 if(preview&&QueueCount()==1){
  int row=-1;
  if(SendMessageW(queue,LB_GETSELITEMS,1,reinterpret_cast<LPARAM>(&row))==1&&row!=current)
   LoadClip(row);
 }
 UpdateQueueHeading();
 InvalidateRect(queue,nullptr,FALSE);
}
static LRESULT CALLBACK QueueProc(HWND h,UINT m,WPARAM w,LPARAM l,UINT_PTR id,DWORD_PTR){
 // In manual mode only the left grip starts a move. Dragging elsewhere
 // continues to use the extended-selection gestures from 1.0.4.
 static int drop=-1;
 static bool moving=false;
 if(m==WM_MOUSEWHEEL||m==WM_VSCROLL||m==LB_SETTOPINDEX||m==WM_SIZE){
  auto result=DefSubclassProc(h,m,w,l);
  RefreshQueueTip();
  return result;
 }
 if(m==WM_LBUTTONDOWN&&queueMode==ordering::Mode::Manual&&!rendering&&
    !(w&(MK_CONTROL|MK_SHIFT))&&LOWORD(l)<QueueGripWidth){
  int i=QueueRowAt({short(LOWORD(l)),short(HIWORD(l))});
  if(i>=0){
   if(SendMessageW(h,LB_GETSEL,i,0)<=0){
    SendMessageW(h,LB_SETSEL,FALSE,-1);SendMessageW(h,LB_SETSEL,TRUE,i);
    SendMessageW(h,LB_SETANCHORINDEX,i,0);QueueSelectionChanged(false);
   }
   SendMessageW(h,LB_SETCARETINDEX,i,FALSE);SetFocus(h);SetCapture(h);
   drop=-1;moving=true;queueGesture=true;return 0;
  }
 }
 if(moving){
  if(m==WM_MOUSEMOVE){
   int y=short(HIWORD(l));
   RECT rc{};GetClientRect(h,&rc);
   int top=int(SendMessageW(h,LB_GETTOPINDEX,0,0));
   if(y<0||y>=rc.bottom)SendMessageW(h,LB_SETTOPINDEX,std::max(0,top+(y<0?-1:1)),0);
   top=int(SendMessageW(h,LB_GETTOPINDEX,0,0));
   int height=std::max(1,int(SendMessageW(h,LB_GETITEMHEIGHT,0,0)));
   drop=std::clamp(top+(std::clamp(y,0,int(rc.bottom))+height/2)/height,0,int(paths.size()));
   if(drop!=dropLine){dropLine=drop;InvalidateRect(h,nullptr,FALSE);}
   return 0;
  }
  if(m==WM_LBUTTONUP||m==WM_CANCELMODE||m==WM_CAPTURECHANGED||(m==WM_KEYDOWN&&w==VK_ESCAPE)){
   moving=false;queueGesture=false;dropLine=-1;
   if(GetCapture()==h)ReleaseCapture();
   InvalidateRect(h,nullptr,FALSE);
   RECT rcDrop{};GetClientRect(h,&rcDrop);
   if(m==WM_LBUTTONUP&&drop>=0&&short(LOWORD(l))>=0&&short(LOWORD(l))<rcDrop.right&&short(HIWORD(l))>=0&&short(HIWORD(l))<rcDrop.bottom)OrderQueue(ID_ORDER_DOWN,drop);
   return 0;
  }
 }
 if((m==WM_KEYDOWN||m==WM_SYSKEYDOWN)&&(w==VK_UP||w==VK_DOWN)&&
    (GetKeyState(VK_MENU)&0x8000)&&queueMode==ordering::Mode::Manual){
  OrderQueue(w==VK_UP?ID_ORDER_UP:ID_ORDER_DOWN);return 0;
 }
 if(m==WM_NCDESTROY)RemoveWindowSubclass(h,QueueProc,id);
 if(m==WM_KEYDOWN&&w=='A'&&(GetKeyState(VK_CONTROL)&0x8000)&&!rendering){
  SendMessageW(h,LB_SETSEL,TRUE,-1);
  QueueSelectionChanged(false);
  return 0;
 }
 if(m==WM_CHAR&&w==1)return 0;
 if(m==WM_LBUTTONDOWN||m==WM_LBUTTONDBLCLK){
  queueGesture=true;
  queueModified=(w&(MK_SHIFT|MK_CONTROL))!=0;
 }
 if(m==WM_LBUTTONUP&&queueGesture){
  bool preview=!queueModified&&!(w&(MK_SHIFT|MK_CONTROL));
  auto result=DefSubclassProc(h,m,w,l);
  queueGesture=false;
  QueueSelectionChanged(preview);
  return result;
 }
 if(m==WM_CAPTURECHANGED||m==WM_CANCELMODE)queueGesture=false;
 return DefSubclassProc(h,m,w,l);
}
static std::wstring FromUtf8(const std::string& bytes){
 if(bytes.empty()||bytes.size()>MAX_PROJECT_BYTES)throw std::runtime_error("Empty or oversized session file");
 int n=MultiByteToWideChar(CP_UTF8,MB_ERR_INVALID_CHARS,bytes.data(),int(bytes.size()),nullptr,0);if(n<=0)throw std::runtime_error("Invalid UTF-8 session file");std::wstring text(n,L'\0');if(MultiByteToWideChar(CP_UTF8,MB_ERR_INVALID_CHARS,bytes.data(),int(bytes.size()),text.data(),n)!=n)throw std::runtime_error("Invalid UTF-8 session file");return text;
}
static int savedFormat=0;
static std::wstring PickProject(bool save){
 ComPtr<IFileDialog> dlg;HRESULT hr=CoCreateInstance(save?CLSID_FileSaveDialog:CLSID_FileOpenDialog,nullptr,CLSCTX_INPROC_SERVER,IID_PPV_ARGS(&dlg));if(FAILED(hr))return {};
 FILEOPENDIALOGOPTIONS opt{};dlg->GetOptions(&opt);dlg->SetOptions(opt|FOS_FORCEFILESYSTEM|FOS_PATHMUSTEXIST|FOS_NOCHANGEDIR|(save?FOS_OVERWRITEPROMPT:FOS_FILEMUSTEXIST));
 COMDLG_FILTERSPEC types[]={{L"TrailCam Editor sessions (*.tce)",L"*.tce"}};dlg->SetFileTypes(1,types);dlg->SetDefaultExtension(L"tce");dlg->SetTitle(save?L"Save editing session":L"Open editing session");
 auto initial=ReadPref(L"SessionDir");if(!sessionPath.empty())initial=fs::path(sessionPath).parent_path().wstring();if(initial.empty())initial=KnownFolder(FOLDERID_Documents);
 ComPtr<IShellItem> folder;if(SUCCEEDED(SHCreateItemFromParsingName(initial.c_str(),nullptr,IID_PPV_ARGS(&folder))))dlg->SetFolder(folder.Get());
 if(save){auto name=sessionPath.empty()?(paths.empty()?L"Untitled.tce":fs::path(paths.front()).stem().wstring()+L".tce"):Name(sessionPath);
  dlg->SetFileName(name.c_str());}
 if(FAILED(dlg->Show(mainWnd)))return {};ComPtr<IShellItem> item;PWSTR p=nullptr;if(FAILED(dlg->GetResult(&item))||FAILED(item->GetDisplayName(SIGDN_FILESYSPATH,&p)))return {};std::wstring result=p;CoTaskMemFree(p);return result;
}
static bool IsProjectPath(const std::wstring& p){return fs::path(p).is_absolute()&&SamePath(fs::path(p).extension().wstring(),L".tce");}
static void SaveProjectAtomic(const std::wstring& file,const std::string& bytes){
 if(!IsProjectPath(file)||bytes.empty()||bytes.size()>MAX_PROJECT_BYTES)throw std::runtime_error("Use a .tce filename; project size limit is 32 MiB");
 auto temp=file+L".tmp-"+RunId();HANDLE h=CreateFileW(temp.c_str(),GENERIC_WRITE,0,nullptr,CREATE_NEW,FILE_ATTRIBUTE_NORMAL,nullptr);if(h==INVALID_HANDLE_VALUE)throw std::runtime_error("Cannot create temporary session file");
 DWORD wrote=0;bool ok=WriteFile(h,bytes.data(),DWORD(bytes.size()),&wrote,nullptr)&&wrote==bytes.size()&&FlushFileBuffers(h);CloseHandle(h);
 if(!ok||!MoveFileExW(temp.c_str(),file.c_str(),MOVEFILE_REPLACE_EXISTING|MOVEFILE_WRITE_THROUGH)){DeleteFileW(temp.c_str());throw std::runtime_error("Cannot publish session file; previous saved project was not intentionally removed");}
}
static SessionData CaptureSession(){
 SessionData s;s.mode=queueMode;s.files=paths;s.fingers=fingerprints;s.edits=plans;s.destination=output;s.selected=current;s.playhead=std::clamp<Ms>(restartSeek>=0?restartSeek:position,0,plans[current].length);s.mute=muted;s.encoder=int(SendMessageW(encoderBox,CB_GETCURSEL,0,0));s.workers=int(SendMessageW(workersBox,CB_GETCURSEL,0,0));s.quality=QualityChoice();wchar_t text[32]{};GetWindowTextW(customBox,text,int(std::size(text)));s.custom=text;if(!ParseCustomMbps(s.custom)&&s.quality!=CUSTOM_QUALITY)s.custom=L"6";s.completed=finalized;s.lastRender=lastRenderReport;s.reviewMs=reviewMs;s.renderMs=lastRenderMs;s.outputBytes=lastOutputBytes;s.outputKnown=lastOutputKnown;return s;
}
// Local project history is append-only by run; each successful run has its own snapshot.
// Recovery is a private, atomic project snapshot, never the named project itself.
static void RecoveryTick(bool force=false){
 static ULONGLONG last=0;auto now=GetTickCount64();if(!recoveryEnabled||recoveryPrompt||loadingSession||paths.empty()||current<0||rendering||!sessionDirty||(!force&&now-last<2000))return;last=now;
 try{auto snapshot=CaptureSession();if(!ParseCustomMbps(snapshot.custom)){snapshot.custom=ReadPref(L"CustomMbps");if(!ParseCustomMbps(snapshot.custom))snapshot.custom=L"6";}auto bytes=Utf8(EncodeSession(snapshot));if(bytes==recoveryBytes)return;SaveProjectAtomic(recoveryPath,bytes);recoveryBytes=std::move(bytes);}catch(...){OutputDebugStringW(L"TCE: recovery snapshot failed.\n");}
}
static fs::path HistoryDir(){wchar_t b[32768]{};DWORD n=GetEnvironmentVariableW(L"LOCALAPPDATA",b,DWORD(std::size(b)));if(!n||n>=std::size(b))throw std::runtime_error("LOCALAPPDATA unavailable");return fs::path(b)/L"TrailCamEditor"/L"History";}
using HistoryIndex=std::map<std::wstring,std::vector<Fingerprint>,OrdinalLess>;
static HistoryIndex ReadHistory(size_t& errors){
 HistoryIndex index;errors=0;try{auto history=HistoryDir();for(int kind=0;kind<2;++kind){auto dir=kind?history.parent_path()/L"CompileHistory":history;try{if(!fs::exists(dir))continue;for(const auto& entry:fs::directory_iterator(dir)){try{if(!entry.is_regular_file()||!SamePath(entry.path().extension().wstring(),L".tce"))continue;auto f=Finger(entry.path().wstring());if(!f.valid||!f.size||f.size>MAX_PROJECT_BYTES)throw std::runtime_error("Invalid history size");std::ifstream in(entry.path(),std::ios::binary);std::string bytes(size_t(f.size),'\0');if(!in.read(bytes.data(),std::streamsize(bytes.size()))||in.peek()!=std::char_traits<char>::eof())throw std::runtime_error("History read failed");auto h=DecodeSession(FromUtf8(bytes));if((!kind&&!h.completed)||(kind&&std::any_of(h.edits.begin(),h.edits.end(),[](const auto& p){return p.state==EditPlan::State::Pending;})))throw std::runtime_error("Incomplete history record");for(size_t i=0;i<h.files.size();++i)index[Name(h.files[i])].push_back(h.fingers[i]);}catch(...){++errors;}}}catch(...){++errors;}}}catch(...){++errors;}return index;
}
static bool InHistory(const HistoryIndex& h,const std::wstring& path,Fingerprint f){auto i=h.find(Name(path));return i!=h.end()&&std::any_of(i->second.begin(),i->second.end(),[&](auto old){return EqualFinger(old,f);});}
static void RefreshHistory(){previouslyFinalized.clear();historyReadErrors=0;if(paths.empty())return;size_t errors=0;auto h=ReadHistory(errors);historyReadErrors=errors;for(size_t i=0;i<paths.size();++i)previouslyFinalized.push_back(i<fingerprints.size()&&InHistory(h,paths[i],fingerprints[i]));if(errors)Status(L"Some history records could not be read; history may be incomplete.");}
static bool WarnHistory(const std::vector<std::wstring>& files){size_t errors=0;auto h=ReadHistory(errors);size_t count=0;std::wstring examples;for(auto& p:files)if(InHistory(h,p,Finger(p))){++count;if(count<=6)examples+=L"\n"+Name(p);}if(!count&&!errors)return true;auto msg=std::to_wstring(count)+L" selected recording(s) match previously finalized or compiled sources, including exclusions."+examples+L"\n\nMatches use filename, size and last-write timestamp (not a content hash). You may intentionally edit these again. No files will be skipped.";if(errors)msg+=L"\nSome history files could not be read; matches may be incomplete.";msg+=L"\n\nContinue with this selection?";return theme::Message(mainWnd,msg.c_str(),L"Editing history",MB_YESNO|MB_ICONWARNING|MB_DEFBUTTON2)==IDYES;}
static void ResetBatchStats(){reviewMs=lastRenderMs=0;lastOutputBytes=0;lastOutputKnown=false;reviewTick=GetTickCount64();}
static void UpdateReviewTime(){auto now=GetTickCount64();auto delta=now-reviewTick;reviewTick=now;if(rendering||paths.empty()||GetForegroundWindow()!=mainWnd||IsIconic(mainWnd)||delta>1000)return;if(std::any_of(plans.begin(),plans.end(),[](const auto& p){return p.state==EditPlan::State::Pending;}))reviewMs+=Ms(delta);}
static std::wstring BytesText(uint64_t n){wchar_t b[64]{};swprintf_s(b,L"%.2f MiB",double(n)/1048576.0);return b;}
static std::wstring Percent(double n){wchar_t b[64]{};swprintf_s(b,L"%.1f%%",n);return b;}
static void RefreshStatsLabel(){if(!statsLabel)return;if(paths.empty()){Text(statsLabel,L"");return;}auto a=CalculateStats(plans,fingerprints);auto label=L"Approved runtime: "+Time(a.kept)+L" / target 35-40 min";auto n=std::count(previouslyFinalized.begin(),previouslyFinalized.end(),true);if(n)label+=L" | [H]: "+std::to_wstring(n);if(historyReadErrors)label+=L" | History incomplete";Text(statsLabel,label);}
static std::wstring StatsText(){auto a=CalculateStats(plans,fingerprints);std::wstring r=L"Recordings: "+std::to_wstring(a.total)+L" | Reviewed: "+std::to_wstring(a.reviewed)+L" | Pending: "+std::to_wstring(a.total-a.reviewed)+L"\nFull: "+std::to_wstring(a.full)+L" | Edited: "+std::to_wstring(a.edited)+L" | Excluded: "+std::to_wstring(a.excluded)+L"\nApproved output videos: "+std::to_wstring(a.segments)+L"\n\nOriginal runtime (known "+std::to_wstring(a.known)+L"/"+std::to_wstring(a.total)+L"): "+Time(a.original)+L"\nApproved retained runtime: "+Time(a.kept)+L"\nRemoved from reviewed footage: "+Time(a.reviewedOriginal-a.kept);if(a.reviewedOriginal)r+=L" ("+Percent(100.0*(a.reviewedOriginal-a.kept)/a.reviewedOriginal)+L")";r+=L"\n35-40 minute target: ";r+=a.kept<2100000?Time(2100000-a.kept)+L" to 35 minutes":a.kept<=2400000?L"Within target":Time(a.kept-2400000)+L" above 40 minutes";r+=L"\n\nApprox. foreground review time (while pending): "+Time(reviewMs)+L"\nSource size: "+BytesText(a.bytes);if(lastRenderMs>0)r+=L"\nLast finalization attempt: "+Time(lastRenderMs);if(lastOutputKnown){r+=L"\nLast attempt output size (successful): "+BytesText(lastOutputBytes);if(a.bytes)r+=L"\nStorage reduction for that run: "+Percent(100.0*(1-double(lastOutputBytes)/double(a.bytes)));}r+=L"\nHistory matches [H]: "+std::to_wstring(std::count(previouslyFinalized.begin(),previouslyFinalized.end(),true));if(historyReadErrors)r+=L" (some history records unreadable)";r+=L"\n\nPending clips are not included in retained runtime. Unknown source durations are omitted until visited. Last render figures are historical.";return r;}
static void ShowStats(){if(!paths.empty())theme::Message(mainWnd,StatsText().c_str(),L"Batch statistics",MB_OK|MB_ICONINFORMATION);else Status(L"Select recordings or open a session first.");}
static void RecordSuccessfulBatch(){
 // Called only on the GUI thread after the render worker has joined successfully.
 try{uint64_t sum=0;bool known=true;for(size_t i=0;i<paths.size();++i)for(auto& j:MakeJobs(paths[i],plans[i],fingerprints[i])){auto f=Finger((fs::path(output)/j.name).wstring());if(!f.valid)known=false;else sum+=f.size;}lastOutputKnown=known;lastOutputBytes=known?sum:0;}catch(...){lastOutputKnown=false;lastOutputBytes=0;}
 try{auto dir=HistoryDir();fs::create_directories(dir);auto file=(dir/(L"Finalized-"+RunId()+L".tce")).wstring();if(fs::exists(file))throw std::runtime_error("History filename collision");SaveProjectAtomic(file,Utf8(EncodeSession(CaptureSession())));lastRenderReport+=L"\nEditing history saved.";}catch(...){lastRenderReport+=L"\nWARNING: output completed, but editing history could not be saved.";}
 RefreshHistory();
}
static void OpenHistoryFolder(){try{auto dir=HistoryDir();fs::create_directories(dir);if(reinterpret_cast<INT_PTR>(ShellExecuteW(mainWnd,L"open",dir.c_str(),nullptr,nullptr,SW_SHOWNORMAL))<=32)throw std::runtime_error("Could not open history folder");}catch(...){theme::Message(mainWnd,L"Could not open the local editing history folder.",L"Editing history",MB_OK|MB_ICONWARNING);}}
static constexpr int RECENT_LIMIT=10;
static void RebuildRecent(){if(!recentMenu)return;while(GetMenuItemCount(recentMenu)>0)DeleteMenu(recentMenu,0,MF_BYPOSITION);if(recentPaths.empty())AppendMenuW(recentMenu,MF_STRING|MF_GRAYED,0,L"(No recent sessions)");for(size_t i=0;i<recentPaths.size();++i){std::wstring label=std::to_wstring(i+1)+L". "+Name(recentPaths[i])+L"  |  "+fs::path(recentPaths[i]).parent_path().wstring();std::wstring escaped;for(auto c:label){escaped+=c;if(c==L'&')escaped+=c;}AppendMenuW(recentMenu,MF_STRING,ID_RECENT_FIRST+i,escaped.c_str());}editorMenus::Refresh(mainWnd,fileMenu,recentMenu);}
static void LoadRecent(){recentPaths.clear();for(int i=0;i<RECENT_LIMIT;++i){auto p=ReadPref((L"RecentSession"+std::to_wstring(i)).c_str());if(!p.empty()&&std::none_of(recentPaths.begin(),recentPaths.end(),[&](auto& x){return SamePath(x,p);}))recentPaths.push_back(p);}RebuildRecent();}
static void RememberRecent(const std::wstring& p){try{recentPaths.erase(std::remove_if(recentPaths.begin(),recentPaths.end(),[&](auto& x){return SamePath(x,p);}),recentPaths.end());recentPaths.insert(recentPaths.begin(),p);if(recentPaths.size()>RECENT_LIMIT)recentPaths.resize(RECENT_LIMIT);for(int i=0;i<RECENT_LIMIT;++i)SavePref((L"RecentSession"+std::to_wstring(i)).c_str(),i<int(recentPaths.size())?recentPaths[i]:L"");RebuildRecent();}catch(...){/* Recent list failure must not invalidate a saved project. */}}
static std::wstring BuildCsv(){auto a=CalculateStats(plans,fingerprints);std::wstring csv=CsvRow({L"source_path",L"source_bytes",L"duration_ms",L"decision",L"buffer_ms",L"approved_retained_ms",L"approved_omitted_ms",L"retained_intervals_ms",L"planned_output_names",L"history_match",L"output_folder",L"session_path",L"batch_review_ms_approx",L"last_render_attempt_ms",L"last_attempt_output_bytes_if_success",L"batch_known_source_ms",L"batch_approved_ms"});for(size_t i=0;i<paths.size();++i){auto& p=plans[i];bool pending=p.state==EditPlan::State::Pending,excluded=p.state==EditPlan::State::Excluded;std::wstring intervals,names; if(!pending&&!excluded){for(auto g:p.Segments()){if(!intervals.empty())intervals+=L"; ";intervals+=std::to_wstring(g.a)+L"-"+std::to_wstring(g.b);}for(auto& j:MakeJobs(paths[i],p,fingerprints[i])){if(!names.empty())names+=L"; ";names+=j.name;}}auto kept=excluded?0:p.Kept();csv+=CsvRow({paths[i],std::to_wstring(fingerprints[i].size),p.length?std::to_wstring(p.length):L"",pending?L"Pending":excluded?L"Excluded":p.Full()?L"Full":p.Segments().size()>1?L"Split":L"Trimmed",std::to_wstring(p.buffer),pending?L"":std::to_wstring(kept),pending?L"":std::to_wstring(p.length-kept),intervals,names,i<previouslyFinalized.size()&&previouslyFinalized[i]?L"Yes":L"No",output,sessionPath,std::to_wstring(reviewMs),lastRenderMs?std::to_wstring(lastRenderMs):L"",lastOutputKnown?std::to_wstring(lastOutputBytes):L"",std::to_wstring(a.original),std::to_wstring(a.kept)});}return csv;}
static void ExportCsv(){if(paths.empty()){Status(L"Select recordings or open a session first.");return;}try{ComPtr<IFileSaveDialog> dlg;if(FAILED(CoCreateInstance(CLSID_FileSaveDialog,nullptr,CLSCTX_INPROC_SERVER,IID_PPV_ARGS(&dlg))))throw std::runtime_error("Cannot open CSV save dialog");FILEOPENDIALOGOPTIONS opts{};dlg->GetOptions(&opts);dlg->SetOptions(opts|FOS_FORCEFILESYSTEM|FOS_OVERWRITEPROMPT|FOS_PATHMUSTEXIST|FOS_NOCHANGEDIR);COMDLG_FILTERSPEC spec[]={{L"CSV reports (*.csv)",L"*.csv"}};dlg->SetFileTypes(1,spec);dlg->SetDefaultExtension(L"csv");dlg->SetTitle(L"Export batch statistics CSV");auto name=sessionPath.empty()?fs::path(paths.front()).stem().wstring():fs::path(sessionPath).stem().wstring();dlg->SetFileName((name+L"-report.csv").c_str());if(FAILED(dlg->Show(mainWnd)))return;ComPtr<IShellItem> item;PWSTR raw=nullptr;if(FAILED(dlg->GetResult(&item))||FAILED(item->GetDisplayName(SIGDN_FILESYSPATH,&raw)))throw std::runtime_error("Cannot get CSV filename");std::wstring file=raw;CoTaskMemFree(raw);if(!SamePath(fs::path(file).extension().wstring(),L".csv"))throw std::runtime_error("Use a .csv filename");auto bytes=std::string("\xef\xbb\xbf")+Utf8(BuildCsv());auto temp=file+L".tmp-"+RunId();HANDLE h=CreateFileW(temp.c_str(),GENERIC_WRITE,0,nullptr,CREATE_NEW,FILE_ATTRIBUTE_NORMAL,nullptr);if(h==INVALID_HANDLE_VALUE)throw std::runtime_error("Cannot create CSV temporary file");DWORD wrote=0;bool ok=bytes.size()<=MAXDWORD&&WriteFile(h,bytes.data(),DWORD(bytes.size()),&wrote,nullptr)&&wrote==bytes.size()&&FlushFileBuffers(h);CloseHandle(h);if(!ok||!MoveFileExW(temp.c_str(),file.c_str(),MOVEFILE_REPLACE_EXISTING|MOVEFILE_WRITE_THROUGH)){DeleteFileW(temp.c_str());throw std::runtime_error("Cannot save CSV report");}Status(L"CSV exported: "+file);}catch(const std::exception& e){std::string t=e.what();theme::Message(mainWnd,std::wstring(t.begin(),t.end()).c_str(),L"CSV export failed",MB_OK|MB_ICONWARNING);}}
static std::wstring DependencyVersion(const std::wstring& exe){try{wchar_t dir[MAX_PATH+1]{},tmp[MAX_PATH+1]{};DWORD n=GetTempPathW(MAX_PATH,dir);if(!n||n>=MAX_PATH||!GetTempFileNameW(dir,L"TCE",0,tmp))return L"Unavailable";std::wstring ver=L"Unavailable";try{if(RunProcess(exe,{L"-version"},tmp,5000,true)){std::istringstream in(ReadBytes(tmp));std::string line;std::getline(in,line);if(!line.empty())ver=FromUtf8(line.substr(0,240));}}catch(...){}DeleteFileW(tmp);return ver;}catch(...){return L"Unavailable";}}
static void ShowAbout(){std::wstring v=L"Not initialized";if(vlc.player&&vlc.libvlc_get_version){try{v=FromUtf8(vlc.libvlc_get_version());}catch(...){}}std::wstring text=L"TrailCam Editor 1.0.6.0\nNative Windows x64 / C++23\nCopyright (c) 2026 Bryan Hochstrasser\nDesigned and developed by Bryan Hochstrasser in collaboration with ChatGPT.\n\nPart of the TrailCam Suite\nReview, trim, split, finalize and compile wildlife recordings.\nOriginal videos are never modified. No AI or cloud dependency.\n\nVLC: "+v+L"\n"+vlcDir+L"\n\nFFmpeg: "+(ffFound?DependencyVersion((fs::path(ffDir)/L"ffmpeg.exe").wstring()):L"Not found")+L"\nFFprobe: "+(ffFound?DependencyVersion((fs::path(ffDir)/L"ffprobe.exe").wstring()):L"Not found")+L"\n"+ffDir;MSGBOXPARAMSW mb{};mb.cbSize=sizeof(mb);mb.hwndOwner=mainWnd;mb.hInstance=inst;mb.lpszText=text.c_str();mb.lpszCaption=L"About TrailCam Editor";mb.dwStyle=MB_OK|MB_USERICON;mb.lpszIcon=MAKEINTRESOURCEW(107);if(theme::ShowDarkAbout(mainWnd,inst,107,mb.lpszCaption,mb.lpszText))return;if(!MessageBoxIndirectW(&mb))theme::Message(mainWnd,text.c_str(),L"About TrailCam Editor",MB_OK|MB_ICONINFORMATION);}
// A format upgrade must not silently dispose of the last compatible project.
// CopyFileW with fail-if-exists prevents reuse of any previous backup.
static std::wstring BackupBeforeUpgrade(const std::wstring& file,int oldFormat,int nextFormat){
 if(nextFormat<=2||oldFormat>=nextFormat)return {};
 auto path=fs::path(file);
 auto stem=path.stem().wstring()+L"-v"+std::to_wstring(oldFormat)+L"-backup";
 for(int i=1;i<=10000;++i){
  auto suffix=i==1?std::wstring{}:L"-"+std::to_wstring(i);
  auto dest=(path.parent_path()/(stem+suffix+L".tce")).wstring();
  if(CopyFileW(file.c_str(),dest.c_str(),TRUE))return dest;
  auto error=GetLastError();
  if(error!=ERROR_FILE_EXISTS&&error!=ERROR_ALREADY_EXISTS)break;
 }
 throw std::runtime_error("Cannot create a compatibility backup. Original unchanged. Use Save As to choose another filename.");
}
static bool SaveSession(bool as){
 if(rendering||paths.empty()||current<0)return false;
 try{
  auto dest=(as||sessionPath.empty())?PickProject(true):sessionPath;
  if(dest.empty())return false;
  if(!IsProjectPath(dest))throw std::runtime_error("Choose a .tce project filename");
  const bool inPlace=!sessionPath.empty()&&SamePath(dest,sessionPath);
  // Keep the current file's format after an upgrade, so changing direction
  // and saving again never generates a series of redundant backup files.
  // Save As to a new path writes the lowest format that stores this order.
  const int format=std::max(inPlace?savedFormat:2,ordering::Format(queueMode));
  auto bytes=Utf8(EncodeSession(CaptureSession(),format));
  std::wstring backup;
  if(inPlace){
   auto checkCurrent=[&]{
    if(!EqualFinger(sessionFileFinger,Finger(dest)))
     throw std::runtime_error("The saved project changed or disappeared. Use Save As to choose another filename.");
   };
   checkCurrent();
   backup=BackupBeforeUpgrade(dest,savedFormat,format);
   if(!backup.empty())checkCurrent();
  }
  SaveProjectAtomic(dest,bytes);
  sessionPath=dest;savedFormat=format;sessionFileFinger=Finger(dest);sessionDirty=false;
  ClearRecovery();SavePref(L"SessionDir",fs::path(dest).parent_path().wstring());
  UpdateSessionTitle();RememberRecent(dest);
  Status(backup.empty()?L"Session saved: "+dest:L"Session saved. Previous format kept in "+backup);
  return true;
 }catch(const std::exception& e){std::string t=e.what();theme::Message(mainWnd,std::wstring(t.begin(),t.end()).c_str(),L"Could not save session",MB_OK|MB_ICONWARNING);return false;}
}
static bool ConfirmDiscard(){if(!sessionDirty)return true;int choice=LabeledChoice(L"Unsaved session",L"Save changes to this editing session before continuing?",L"Save",L"Discard");return choice==IDNO||(choice==IDYES&&SaveSession(false));}
static void ClearPlayback(){ResetScrub();if(GetCapture()==timeline)ReleaseCapture();opening=seekable=initialPause=haveClip=clipVideoLimited=false;duration=position=wanted=0;restartSeek=-1;if(vlc.player)vlc.libvlc_media_player_stop(vlc.player);Text(playBtn,L"Play");RefreshClock();InvalidateRect(video,nullptr,TRUE);}
static void PopulateQueue(){RefreshHistory();SendMessageW(queue,WM_SETREDRAW,FALSE,0);SendMessageW(queue,LB_RESETCONTENT,0,0);for(size_t i=0;i<paths.size();++i){auto label=std::to_wstring(i+1)+L". "+Name(paths[i]);SendMessageW(queue,LB_ADDSTRING,0,reinterpret_cast<LPARAM>(label.c_str()));}SendMessageW(queue,WM_SETREDRAW,TRUE,0);InvalidateRect(queue,nullptr,TRUE);RequestSample();}
static void NewSession(){if(rendering||!ConfirmDiscard())return;ClearRecovery();editHistory.Clear();queueMode=ordering::Mode::Name;ClearPlayback();paths.clear();plans.clear();fingerprints.clear();current=-1;sessionPath.clear();sessionFileFinger={};sessionDirty=false;finalized=false;lastRenderReport.clear();ResetBatchStats();PopulateQueue();Text(clipLabel,L"Select MP4 recordings");SendMessageW(renderBar,PBM_SETPOS,0,0);UpdateSessionTitle();RefreshPlan();Enable();Status(L"New session. Select MP4 recordings or open a saved session.");}
static bool CheckSourcePaths(const SessionData& s){
 std::vector<std::wstring> ordered=s.files;for(auto& p:ordered)if(!fs::path(p).is_absolute()||!SamePath(fs::path(p).extension().wstring(),L".mp4"))return false;
 std::sort(ordered.begin(),ordered.end(),LessPath);return std::adjacent_find(ordered.begin(),ordered.end(),SamePath)==ordered.end();
}
static bool VerifyOrRelink(SessionData& s,bool& relocated){
 if(!CheckSourcePaths(s))throw std::runtime_error("Invalid or duplicate source path in session");
 std::vector<size_t> bad;std::wstring examples;size_t missing=0,changed=0;
 for(size_t i=0;i<s.files.size();++i){auto f=Finger(s.files[i]);if(EqualFinger(f,s.fingers[i]))continue;bad.push_back(i);if(f.valid)++changed;else ++missing;if(bad.size()<=5)examples+=L"\n"+s.files[i];}
 if(bad.empty())return true;
 auto msg=L"Missing sources: "+std::to_wstring(missing)+L"\nModified sources: "+std::to_wstring(changed)+L"\n"+examples+L"\n\nLocate a folder containing the original files? Each replacement must match the saved size and last-write timestamp. Otherwise opening is canceled.";
 if(theme::Message(mainWnd,msg.c_str(),L"Source verification failed",MB_YESNO|MB_ICONWARNING|MB_DEFBUTTON2)!=IDYES)return false;
 auto folder=Pick(true,fs::path(s.files[bad.front()]).parent_path().wstring(),L"Locate original source recordings");if(folder.empty())return false;
 for(auto i:bad){auto candidate=(fs::path(folder.front())/Name(s.files[i])).wstring();if(!EqualFinger(s.fingers[i],Finger(candidate))){theme::Message(mainWnd,(L"Matching original not found:\n"+candidate+L"\n\nThe current session was not replaced.").c_str(),L"Relink failed",MB_OK|MB_ICONWARNING);return false;}s.files[i]=std::move(candidate);}
 if(!CheckSourcePaths(s))throw std::runtime_error("Relinking would duplicate source paths");relocated=true;return true;
}
static void OpenSession(const std::wstring& recent=L"",bool recovered=false){
 if(rendering)return;
 try{auto file=recent.empty()?PickProject(false):recent;if(file.empty())return;if(!IsProjectPath(file))throw std::runtime_error("Choose a .tce project file");auto before=Finger(file);if(!before.valid||before.size>MAX_PROJECT_BYTES||!before.size)throw std::runtime_error("Invalid project file size");std::ifstream stream(fs::path(file),std::ios::binary);std::string bytes(size_t(before.size),'\0');if(!stream.read(bytes.data(),std::streamsize(bytes.size()))||stream.peek()!=std::char_traits<char>::eof())throw std::runtime_error("Could not read exact project size");auto s=DecodeSession(FromUtf8(bytes));if(!EqualFinger(before,Finger(file)))throw std::runtime_error("Project changed while reading");if(!s.destination.empty()&&!fs::path(s.destination).is_absolute())throw std::runtime_error("Invalid project output folder");bool relocated=false;if(!VerifyOrRelink(s,relocated)||!ConfirmDiscard())return;if(!EqualFinger(before,Finger(file)))throw std::runtime_error("Project changed while opening (possibly saved in the current session). Open it again.");
  // Verify again after modal dialogs, then replace the live queue only after successful parsing and verification.
  for(size_t i=0;i<s.files.size();++i)if(!EqualFinger(s.fingers[i],Finger(s.files[i])))throw std::runtime_error("Source changed while opening session");
  if(!recovered)ClearRecovery();editHistory.Clear();queueMode=s.mode;savedFormat=recovered?0:s.sourceFormat;ClearPlayback();paths=std::move(s.files);fingerprints=std::move(s.fingers);plans=std::move(s.edits);output=std::move(s.destination);sessionPath=recovered?L"":file;sessionFileFinger=recovered?Fingerprint{}:before;sessionDirty=relocated||recovered;finalized=s.completed;lastRenderReport=std::move(s.lastRender);reviewMs=s.reviewMs;lastRenderMs=s.renderMs;lastOutputBytes=s.outputBytes;lastOutputKnown=s.outputKnown;reviewTick=GetTickCount64();current=-1;muted=s.mute;Text(muteBtn,muted?L"Unmute (M)":L"Mute (M)");
  SendMessageW(encoderBox,CB_SETCURSEL,s.encoder,0);SendMessageW(workersBox,CB_SETCURSEL,s.workers,0);SendMessageW(qualityBox,CB_SETCURSEL,s.quality,0);loadingSession=true;Text(customBox,s.custom);loadingSession=false;Text(outLabel,output.empty()?L"No output folder selected":output);sourceDir=fs::path(paths.front()).parent_path().wstring();if(!recovered)SavePref(L"SessionDir",fs::path(file).parent_path().wstring());SendMessageW(renderBar,PBM_SETPOS,0,0);PopulateQueue();LoadClip(s.selected,s.playhead);UpdateSessionTitle();RefreshPlan();Enable();if(!recovered)RememberRecent(file);Status((recovered?std::wstring(L"Recovered unsaved session; save as a new project. "):std::wstring(L"Session opened; "))+std::to_wstring(paths.size())+L" sources verified."+(relocated?L" Save to retain relocated paths.":L""));
 }catch(const std::exception& e){std::string t=e.what();theme::Message(mainWnd,std::wstring(t.begin(),t.end()).c_str(),L"Could not open session",MB_OK|MB_ICONWARNING);}
}

static void InitRecovery(){
 // Exclusive file handle prevents simultaneous TCE instances from overwriting recovery.
 try{auto dir=HistoryDir().parent_path()/L"Recovery";fs::create_directories(dir);recoveryPath=(dir/L"Unsaved.tce").wstring();auto lock=(dir/L"Recovery.lock").wstring();recoveryLock=CreateFileW(lock.c_str(),GENERIC_READ|GENERIC_WRITE,0,nullptr,OPEN_ALWAYS,FILE_ATTRIBUTE_NORMAL,nullptr);if(recoveryLock==INVALID_HANDLE_VALUE){recoveryLock=nullptr;Status(L"Recovery unavailable in this instance; save sessions manually.");return;}recoveryEnabled=true;
  if(Finger(recoveryPath).valid){recoveryPrompt=true;int choice=LabeledChoice(L"Recover unsaved session?",L"An unsaved recovery snapshot remains from a previous run. Recover it, discard it, or leave it untouched?",L"Recover",L"Discard");if(choice==IDYES){OpenSession(recoveryPath,true);if(paths.empty())recoveryEnabled=false;}else if(choice==IDNO)ClearRecovery();else recoveryEnabled=false;recoveryPrompt=false;}
 }catch(...){recoveryEnabled=false;recoveryPrompt=false;Status(L"Automatic recovery unavailable; save sessions manually.");}
}
static void OpenOutputFolder(){std::error_code ec;if(output.empty()||!fs::is_directory(output,ec)||reinterpret_cast<INT_PTR>(ShellExecuteW(mainWnd,L"open",output.c_str(),nullptr,nullptr,SW_SHOWNORMAL))<=32)theme::Message(mainWnd,L"Choose an existing output folder first.",L"Output folder",MB_OK|MB_ICONWARNING);}
static void ShowKeys(){theme::Message(mainWnd,L"Playback: Space = Play/Pause; M = Mute\nLeft/Right = Seek 1 second\nComma/Period = Approximate previous/next frame\nCtrl+Left/Right = Previous/next recording\n\nEditing: A = Arrival; D = Departure\nI/O = Gap start/end; G = New gap; R = Reset\nEnter = Accept; X = Exclude\nCtrl+Z = Undo; Ctrl+Y or Ctrl+Shift+Z = Redo\nManual queue: Alt+Up/Down = Move selection\n\nSessions: Ctrl+N = New; Ctrl+O = Open\nCtrl+S = Save; Ctrl+Shift+S = Save As",L"Keyboard shortcuts",MB_OK|MB_ICONINFORMATION);}
// Never unload an active VLC runtime just to change its configured directory.
static void ChooseVlcFolder(){
 if(!vlc.player){if(InitVlc(true)&&current>=0)LoadClip(current,std::max<Ms>(0,restartSeek));return;}
 auto selected=Pick(true,vlcDir,L"Select VLC installation (current active folder shown)");
 if(selected.empty())return;
 auto p=selected.front();std::error_code ec;
 if(fs::equivalent(fs::path(p),fs::path(vlcDir),ec)||SamePath(p,vlcDir)){
  Status(L"VLC 3.x ready: "+vlcDir+(ffFound?L" | FFmpeg found":L" | FFmpeg missing")+TipStatus());return;
 }
 ec.clear();bool valid=fs::is_regular_file(fs::path(p)/L"libvlc.dll",ec);
 ec.clear();valid=valid&&fs::is_regular_file(fs::path(p)/L"libvlccore.dll",ec);
 ec.clear();valid=valid&&fs::is_directory(fs::path(p)/L"plugins",ec);
 if(!valid){theme::Message(mainWnd,L"Select the VLC installation folder containing libvlc.dll, libvlccore.dll and the plugins folder. The current player remains active.",L"VLC folder",MB_OK|MB_ICONWARNING);return;}
 auto msg=L"Use this VLC folder on the next launch?\n\n"+p+L"\n\nThe current player remains active until you close and reopen TrailCam Editor. The new installation will be tested at startup.";
 if(theme::Message(mainWnd,msg.c_str(),L"Change VLC folder",MB_YESNO|MB_ICONQUESTION|MB_DEFBUTTON2)==IDYES){
  SavePref(L"VlcDir",p);Status(L"VLC folder saved for next launch. Current player remains active.");
 }
}
static void SelectFiles(){auto p=Pick(false,sourceDir,L"Select trail camera recordings (Shift-click or Ctrl-click)");if(p.empty())return;std::sort(p.begin(),p.end(),LessPath);p.erase(std::unique(p.begin(),p.end(),SamePath),p.end());if(p.size()>MAX_PROJECT_CLIPS){Status(L"Select at most 20,000 recordings per session.");return;}if(!WarnHistory(p)||!ConfirmDiscard())return;ClearRecovery();sourceDir=fs::path(p.front()).parent_path().wstring();SavePref(L"SourceDir",sourceDir);editHistory.Clear();queueMode=ordering::Mode::Name;ClearPlayback();paths=std::move(p);current=-1;finalized=false;sessionPath.clear();sessionFileFinger={};lastRenderReport.clear();ResetBatchStats();sessionDirty=true;fingerprints.clear();for(auto& path:paths)fingerprints.push_back(Finger(path));SendMessageW(renderBar,PBM_SETPOS,0,0);plans.assign(paths.size(),NewDefaultPlan());PopulateQueue();LoadClip(0);UpdateSessionTitle();}
// Queue membership changes do not modify source files or the on-disk named session.
// Keep the three parallel vectors transactional until all new records are validated.
struct QueueEntry {std::wstring path;EditPlan plan;Fingerprint finger;};
// Resolve the same UTC key for sorting and compilation. Reopened sessions have
// fingerprints but no cached keys. Skip excluded clips when only compiling.
static void ReadCalendarStamp(const std::wstring& path,Fingerprint& finger){
 if(finger.calendarStamp)return;
 std::ifstream stream(fs::path(path),std::ios::binary);
 auto stamp=stream?ordering::MovieTime(stream,finger.size):0;
 finger.usedModified=!stamp;
 finger.calendarStamp=stamp?stamp:finger.stamp;
}
static void EnsureCalendarDates(const std::vector<std::wstring>& files,std::vector<Fingerprint>& fingers,
                                const std::vector<EditPlan>* approvedOnly=nullptr){
 if(fingers.size()!=files.size()||(approvedOnly&&approvedOnly->size()!=files.size()))
  throw std::runtime_error("Invalid date source list");
 auto missing=[&](size_t i){
  return !fingers[i].calendarStamp&&(!approvedOnly||approvedOnly->at(i).state==EditPlan::State::Approved);
 };
 size_t total=0;
 for(size_t i=0;i<files.size();++i)if(missing(i))++total;
 if(!total)return;
 struct Progress {
  ComPtr<IProgressDialog> dlg;
  ~Progress(){if(dlg)dlg->StopProgressDialog();}
 } progress;
 auto& dialog=progress.dlg;
 if(SUCCEEDED(CoCreateInstance(CLSID_ProgressDialog,nullptr,CLSCTX_INPROC_SERVER,IID_IProgressDialog,reinterpret_cast<void**>(dialog.GetAddressOf())))){
  dialog->SetTitle(L"TrailCam Editor");
  dialog->SetLine(1,L"Reading MP4 creation dates...",FALSE,nullptr);
  dialog->StartProgressDialog(mainWnd,nullptr,PROGDLG_MODAL|PROGDLG_NOTIME,nullptr);
 }
 size_t done=0;
 for(size_t i=0;i<files.size();++i){
  if(!missing(i))continue;
  if(dialog){
   if(dialog->HasUserCancelled())throw std::runtime_error("Reading MP4 dates was cancelled");
   dialog->SetProgress(DWORD(done),DWORD(total));
  }
  ReadCalendarStamp(files[i],fingers[i]);
  ++done;
 }
}
static std::vector<unsigned char> SelectedRows(){
 std::vector<unsigned char> mask(paths.size(),0);
 int n=QueueCount();
 if(n>0){
  std::vector<int> rows(n);
  if(SendMessageW(queue,LB_GETSELITEMS,n,reinterpret_cast<LPARAM>(rows.data()))!=n)
   throw std::runtime_error("Selection changed");
  for(auto i:rows)mask.at(i)=1;
 }
 return mask;
}
static void ApplyOrder(const ordering::Rows& rows,ordering::Mode mode){
 if(paths.size()!=rows.size()||current<0)throw std::runtime_error("Queue changed");
 auto inverse=ordering::Inverse(rows);
 auto selected=SelectedRows();
 int caret=int(SendMessageW(queue,LB_GETCARETINDEX,0,0));
 int anchor=int(SendMessageW(queue,LB_GETANCHORINDEX,0,0));
 auto remap=[&](int i){return inverse.at(i>=0&&i<int(paths.size())?i:current);};
 int focus=remap(caret),pivot=remap(anchor),active=remap(current);
 if(!std::is_sorted(rows.begin(),rows.end())){
  std::vector<std::wstring> names;
  std::vector<EditPlan> next;
  std::vector<Fingerprint> fingers;
  std::vector<bool> flags;
  for(auto i:rows){
   names.push_back(paths.at(i));next.push_back(plans.at(i));fingers.push_back(fingerprints.at(i));
   flags.push_back(size_t(i)<previouslyFinalized.size()&&previouslyFinalized[i]);
  }
  paths.swap(names);plans.swap(next);fingerprints.swap(fingers);previouslyFinalized.swap(flags);
  current=active;
  SendMessageW(queue,WM_SETREDRAW,FALSE,0);
  SendMessageW(queue,LB_RESETCONTENT,0,0);
  for(size_t i=0;i<rows.size();++i){
   auto name=std::to_wstring(i+1)+L". "+Name(paths[i]);
   SendMessageW(queue,LB_ADDSTRING,0,reinterpret_cast<LPARAM>(name.c_str()));
   if(selected[rows[i]])SendMessageW(queue,LB_SETSEL,TRUE,i);
  }
  SendMessageW(queue,LB_SETANCHORINDEX,pivot,0);
  SendMessageW(queue,LB_SETCARETINDEX,focus,FALSE);
  SendMessageW(queue,WM_SETREDRAW,TRUE,0);
  InvalidateRect(queue,nullptr,TRUE);
  Text(clipLabel,std::to_wstring(current+1)+L" / "+std::to_wstring(paths.size())+L"   "+Name(paths[current]));
  if(rows.front()!=0)RequestSample();
 }
 queueMode=mode;finalized=false;MarkSessionDirty();
}
static void FinishOrder(){
 RefreshPlan();Enable();RecoveryTick(true);
}
// Both sorting and adding files use identical keys and tie breaking.
static ordering::Rows SortedRows(ordering::Mode mode,const std::vector<std::wstring>& names,
                                 std::vector<Fingerprint>& fingers){
 bool calendar=ordering::Column(mode)==ordering::Mode::Date;
 if(calendar)EnsureCalendarDates(names,fingers);
 auto rows=ordering::Identity(int(names.size()));
 std::sort(rows.begin(),rows.end(),[&](int a,int b){
  if(calendar&&fingers[a].calendarStamp!=fingers[b].calendarStamp)
   return fingers[a].calendarStamp<fingers[b].calendarStamp;
  return LessPath(names[a],names[b]);
 });
 if(ordering::Descending(mode))std::reverse(rows.begin(),rows.end());
 return rows;
}
static void OrderQueue(int command,int slot){
 if(rendering||paths.empty()||current<0)return;
 try{
  edits::Step step;step.oldMode=queueMode;
  step.order=ordering::Identity(int(paths.size()));
  if(command==ID_ORDER_NAME||command==ID_ORDER_DATE){
   auto column=command==ID_ORDER_NAME?ordering::Mode::Name:ordering::Mode::Date;
   step.newMode=ordering::Next(queueMode,column);
   step.action=std::wstring(L"Sort by ")+ordering::Description(step.newMode);
   // Date mode already has a verified order. Reverse it without reopening
   // every MP4 on the NAS, including when restoring a saved queue.
   if(column==ordering::Mode::Date&&ordering::Column(queueMode)==column)
    std::reverse(step.order.begin(),step.order.end());
   else step.order=SortedRows(step.newMode,paths,fingerprints);
  }else{
   step.newMode=ordering::Mode::Manual;step.action=L"Manual Order";
   if(command!=ID_ORDER_MANUAL){
    if(queueMode!=ordering::Mode::Manual||QueueCount()<1)return;
    step.action=L"Move Recordings";
    auto mask=SelectedRows();
    step.order=slot>=0?ordering::Drop(mask,slot):ordering::Move(mask,command==ID_ORDER_DOWN);
   }
  }
  if(step.oldMode==step.newMode&&std::is_sorted(step.order.begin(),step.order.end()))return;
  ApplyOrder(step.order,step.newMode);
  editHistory.Push(std::move(step));FinishOrder();
  if(queueMode==ordering::Mode::Manual)Status(L"Manual order. Use the arrows or drag a selected row by its left edge.");
  else Status(std::wstring(L"Sorted by ")+ordering::Description(queueMode)+L". Click the highlighted button to reverse.");
 }catch(const std::exception&){Status(L"Queue sort cancelled or unavailable. Check access to the recordings.");}
}
static void SortQueueEntries(std::vector<QueueEntry>& entries){
 if(queueMode==ordering::Mode::Manual)return;
 std::vector<std::wstring> names;std::vector<Fingerprint> fingers;
 for(auto& e:entries){names.push_back(e.path);fingers.push_back(e.finger);}
 auto rows=SortedRows(queueMode,names,fingers);
 std::vector<QueueEntry> sorted;sorted.reserve(rows.size());
 for(auto i:rows){entries[i].finger=fingers[i];sorted.push_back(std::move(entries[i]));}
 entries.swap(sorted);
}
static void QueueMembershipChanged(){
 editHistory.Branch();
 std::map<std::wstring,bool,OrdinalLess> retained;
 for(auto& path:paths)retained.emplace(path,true);
 editHistory.ForgetIf([&](const edits::Step& s){return !s.order.empty()||!retained.contains(s.path);});
 finalized=false;lastRenderMs=0;lastOutputBytes=0;lastOutputKnown=false;lastRenderReport.clear();
 SendMessageW(renderBar,PBM_SETPOS,0,0);MarkSessionDirty();
}
static void AddQueueFiles(){
 if(rendering)return;
 if(paths.empty()){SelectFiles();SetFocus(mainWnd);return;}
 try{
  auto incoming=Pick(false,sourceDir,L"Add recordings to the current session (Shift-click or Ctrl-click)");if(incoming.empty())return;
  if(paths.size()!=plans.size()||paths.size()!=fingerprints.size()||current<0||current>=int(paths.size()))throw std::runtime_error("Invalid current session queue");
  if(queueMode!=ordering::Mode::Manual)std::sort(incoming.begin(),incoming.end(),LessPath);
  std::map<std::wstring,bool,OrdinalLess> known;for(const auto& p:paths)known.emplace(p,true);
  std::vector<std::wstring> added;size_t duplicates=0;
  for(const auto& p:incoming){if(!known.emplace(p,true).second){++duplicates;continue;}added.push_back(p);}
  if(added.empty()){Status(L"No new recordings added; "+std::to_wstring(duplicates)+L" duplicate selection(s) skipped.");SetFocus(mainWnd);return;}
  if(added.size()>MAX_PROJECT_CLIPS-paths.size())throw std::runtime_error("A session may contain at most 20,000 recordings");
  if(!WarnHistory(added))return;
  std::vector<QueueEntry> entries;entries.reserve(paths.size()+added.size());
  for(size_t i=0;i<paths.size();++i)entries.push_back({paths[i],plans[i],fingerprints[i]});
  for(const auto& p:added){auto f=Finger(p);if(!f.valid)throw std::runtime_error("An added recording could not be accessed; no recordings added");entries.push_back({p,NewDefaultPlan(),f});}
  SortQueueEntries(entries);
  auto activePath=paths[current];int selected=-1;
  std::vector<std::wstring> nextPaths;std::vector<EditPlan> nextPlans;std::vector<Fingerprint> nextFingers;
  nextPaths.reserve(entries.size());nextPlans.reserve(entries.size());nextFingers.reserve(entries.size());
  for(auto& e:entries){if(SamePath(e.path,activePath))selected=int(nextPaths.size());nextPaths.push_back(std::move(e.path));nextPlans.push_back(std::move(e.plan));nextFingers.push_back(e.finger);}
  if(selected<0)throw std::runtime_error("Current recording could not be preserved");
  auto newSourceDir=fs::path(added.front()).parent_path().wstring();
  // Commit together; do not reload VLC or reset any editing/playback state.
  paths.swap(nextPaths);plans.swap(nextPlans);fingerprints.swap(nextFingers);current=selected;
  sourceDir=std::move(newSourceDir);SavePref(L"SourceDir",sourceDir);QueueMembershipChanged();
  PopulateQueue();CenterQueue();Text(clipLabel,std::to_wstring(current+1)+L" / "+std::to_wstring(paths.size())+L"   "+Name(paths[current]));
  RefreshPlan();Enable();RecoveryTick(true);SetFocus(mainWnd);
  Status(L"Added "+std::to_wstring(added.size())+L" recording(s); "+std::to_wstring(duplicates)+L" duplicate selection(s) skipped. Existing plans retained.");
 }catch(const std::exception& e){std::string t=e.what();theme::Message(mainWnd,std::wstring(t.begin(),t.end()).c_str(),L"Add recordings",MB_OK|MB_ICONWARNING);Enable();}
}
// Build a complete replacement before disturbing playback or the live session.
// Retain the active clip, or use its next surviving neighbor, falling back to the last.
struct QueueChange {
 std::vector<std::wstring> files;
 std::vector<EditPlan> edits;
 std::vector<Fingerprint> fingers;
 int active=-1;
 bool reload=false;
 int approved=0,excluded=0,pending=0;
};
static QueueChange PrepareRemoval(const std::vector<int>& rows,int active,
 const std::vector<std::wstring>& files,const std::vector<EditPlan>& edits,
 const std::vector<Fingerprint>& fingers){
 if(active<0||active>=int(files.size())||files.size()!=edits.size()||files.size()!=fingers.size()
    ||rows.empty()||rows.size()>files.size())throw std::runtime_error("Invalid queue");
 QueueChange change;
 std::vector<unsigned char> removed(files.size(),0);
 for(int row:rows){
  if(row<0||row>=int(files.size())||removed[row])throw std::runtime_error("Invalid selection");
  removed[row]=1;
  if(edits[row].state==EditPlan::State::Approved)++change.approved;
  else if(edits[row].state==EditPlan::State::Excluded)++change.excluded;
  else ++change.pending;
 }
 change.reload=removed[active]!=0;
 auto kept=files.size()-rows.size();
 change.files.reserve(kept);change.edits.reserve(kept);change.fingers.reserve(kept);
 for(size_t i=0;i<files.size();++i){
  if(int(i)==active)change.active=int(change.files.size());
  if(removed[i])continue;
  change.files.push_back(files[i]);change.edits.push_back(edits[i]);change.fingers.push_back(fingers[i]);
 }
 change.active=std::min(change.active,int(kept)-1);
 return change;
}
static void RemoveQueueFile(){
 if(rendering||current<0||current>=int(paths.size()))return;
 int count=QueueCount();
 if(count<=0||count>int(paths.size())||SendMessageW(queue,LB_GETCOUNT,0,0)!=int(paths.size()))return;
 QueueChange change;
 std::wstring msg;
 try{
  std::vector<int> rows(count);
  if(SendMessageW(queue,LB_GETSELITEMS,count,reinterpret_cast<LPARAM>(rows.data()))!=count)return;
  change=PrepareRemoval(rows,current,paths,plans,fingerprints);
  if(count==1){
   msg=L"Remove this recording from the current session?\n\n"+Name(paths[rows.front()])+
    L"\nStatus: "+(change.approved?L"Approved":change.excluded?L"Excluded":L"Pending");
  }else{
   msg=L"Remove "+std::to_wstring(count)+L" recordings from the current session?\n\nApproved: "+
    std::to_wstring(change.approved)+L"\nExcluded: "+std::to_wstring(change.excluded)+L"\nPending: "+std::to_wstring(change.pending);
  }
  msg+=L"\n\nThis removes the selected recordings and their editing plans from this session only. Original files and existing output videos will not be deleted.";
  if(change.files.empty())msg+=L"\n\nThis clears the entire queue and starts an empty untitled session. Unsaved edits will be lost. Any saved .tce file remains unchanged on disk.";
 }catch(...){Status(L"Could not prepare queue removal. No recordings removed.");return;}
 if(theme::Message(mainWnd,msg.c_str(),count==1?L"Remove recording":L"Remove recordings",
    MB_YESNO|MB_ICONQUESTION|MB_DEFBUTTON2)!=IDYES){SetFocus(queue);return;}
 if(change.files.empty()){
  ClearRecovery();editHistory.Clear();queueMode=ordering::Mode::Name;ClearPlayback();paths.clear();plans.clear();fingerprints.clear();current=-1;sessionPath.clear();sessionFileFinger={};sessionDirty=false;finalized=false;lastRenderReport.clear();ResetBatchStats();PopulateQueue();Text(clipLabel,L"Select MP4 recordings");SendMessageW(renderBar,PBM_SETPOS,0,0);UpdateSessionTitle();RefreshPlan();Enable();SetFocus(mainWnd);Status(L"Queue cleared. Original recordings and output videos are unchanged.");return;
 }
 if(change.reload)ClearPlayback();
 paths.swap(change.files);plans.swap(change.edits);fingerprints.swap(change.fingers);
 current=change.reload?-1:change.active;
 QueueMembershipChanged();PopulateQueue();
 if(change.reload)LoadClip(change.active);
 else{CenterQueue();Text(clipLabel,std::to_wstring(current+1)+L" / "+std::to_wstring(paths.size())+L"   "+Name(paths[current]));}
 RefreshPlan();Enable();RecoveryTick(true);SetFocus(mainWnd);
 Status(std::to_wstring(count)+(count==1?L" recording removed from session.":L" recordings removed from session.")+L" Original files untouched.");
}
static void StartScrub(){
 if(scrub==ScrubPhase::Live)return;
 if(scrub==ScrubPhase::Idle){restorePlaying=vlc.libvlc_media_player_get_state(vlc.player)==3;lastSeekAt=0;}
 scrub=ScrubPhase::Live;scrubPhaseAt=GetTickCount64();ApplyMute();
 int state=vlc.libvlc_media_player_get_state(vlc.player);
 if(state==4)vlc.libvlc_media_player_set_pause(vlc.player,0);
}
static void Seek(Ms t,bool /*force*/){
 if(!haveClip||!seekable||duration<=0)return;
 wanted=std::clamp<Ms>(t,0,duration-1);if(wanted!=position)MarkSessionDirty();position=wanted;
 if(opening){if(restartSeek>=0)restartSeek=wanted;RefreshClock();return;}
 StartScrub();pendingSeek=true;RefreshClock();
}
static Ms FrameStepMs(float fps){return std::isfinite(fps)&&fps>=1&&fps<=240?Ms(std::llround(1000.0/fps)):33;}
static void StepFrame(int direction){if(!haveClip||opening||!seekable||!duration)return;float fps=vlc.libvlc_media_player_get_fps?vlc.libvlc_media_player_get_fps(vlc.player):0;Seek(position+direction*FrameStepMs(fps),true);restorePlaying=false;}
static void FinishScrub(){scrub=ScrubPhase::Idle;pendingSeek=false;restorePlaying=false;ApplyMute();Status(L"Ready. Space: play/pause | Left/Right: seek 1s | Ctrl+Left/Right: previous/next | M: mute");}
static void TogglePlay(){
 if(!haveClip||opening)return;
 if(scrub!=ScrubPhase::Idle){bool play=!restorePlaying;ResetScrub();if(GetCapture()==timeline)ReleaseCapture();vlc.libvlc_media_player_set_pause(vlc.player,play?0:1);ApplyMute();return;}
 auto s=vlc.libvlc_media_player_get_state(vlc.player);if(s==6||s==5||(clipVideoLimited&&position>=duration)){LoadClip(current);initialPause=true;return;}vlc.libvlc_media_player_set_pause(vlc.player,s==3?1:0);
}
static void Tick(){if(!vlc.player||!haveClip)return;auto now=GetTickCount64();int s=vlc.libvlc_media_player_get_state(vlc.player);
 if(s==7){ResetScrub();if(GetCapture()==timeline)ReleaseCapture();opening=false;haveClip=false;ApplyMute();Status(L"VLC reported a playback error.");Enable();return;}
 if(opening){Ms len=vlc.libvlc_media_player_get_length(vlc.player);if(len>0&&vlc.libvlc_media_player_has_vout(vlc.player)>0&&(s==3||s==4)){
  if(!initialPause&&restartSeek<0)vlc.libvlc_media_player_set_pause(vlc.player,1);
  duration=len;clipVideoLimited=false;bool needsReview=false;
  if(auto p=Plan()){
   Ms limit=current>=0&&current<int(fingerprints.size())?CachedVideoLimit(paths[current],len,fingerprints[current]):0;
   if(limit>0){
    if(!p->length){p->length=limit;MarkSessionDirty();LogDurationAdjustment(paths[current],len,limit);}
    else if(p->length!=limit&&std::abs(p->length-len)<=250){auto before=p->length;if(ConstrainPlan(*p,limit)){finalized=false;MarkSessionDirty();LogDurationAdjustment(paths[current],before,limit);}else needsReview=true;}
    if(p->length==limit){duration=limit;clipVideoLimited=true;}
   }
   if(!p->length){p->length=len;MarkSessionDirty();}
   else if(p->length!=duration){
    // Do not discard a previously saved approval just because FFprobe is
    // unavailable to verify a shorter timeline. Editing remains blocked.
    if(limit>0||p->length>len){p->state=EditPlan::State::Pending;finalized=false;MarkSessionDirty();}
   }
   RefreshPlan();
  }
  seekable=vlc.libvlc_media_player_is_seekable(vlc.player)!=0;opening=false;
  if(restartSeek>=0){wanted=position=std::clamp<Ms>(restartSeek,0,duration-1);restartSeek=-1;pendingSeek=true;lastSeekAt=0;scrub=ScrubPhase::Live;scrubPhaseAt=now;}
  ApplyMute();Status(Plan()&&Plan()->length!=duration?L"Video duration differs from draft; editing blocked. Verify FFprobe and reopen the clip.":needsReview?L"Video shorter than container; an existing marker requires manual review.":clipVideoLimited?L"Video ends at "+Time(duration)+L"; non-video tail omitted from the editing timeline.":seekable?L"Ready. Space: play/pause | Left/Right: seek 1s | Ctrl+Left/Right: previous/next | M: mute":L"Ready, but VLC reports that this recording cannot be seeked.");Enable();
 }else if(now-openedAt>10000){ResetScrub();if(GetCapture()==timeline)ReleaseCapture();opening=false;haveClip=false;vlc.libvlc_media_player_stop(vlc.player);Status(L"Timed out opening this recording. Try another clip.");Enable();return;}else return;}
 if(scrub==ScrubPhase::Live){
  if(s==5||s==6){restartSeek=wanted;pendingSeek=true;ApplyMute();if(vlc.libvlc_media_player_play(vlc.player)==0){opening=true;openedAt=now;Status(L"Reopening recording for seek...");}else{ResetScrub();ApplyMute();Status(L"Unable to restart playback.");}RefreshClock();return;}
  if(s!=3){
   if(now-scrubPhaseAt>=PAUSE_TIMEOUT*3){LogSeekIssue(L"resume timeout",s,vlc.libvlc_media_player_get_time(vlc.player),now-scrubPhaseAt);ResetScrub();if(GetCapture()==timeline)ReleaseCapture();vlc.libvlc_media_player_set_pause(vlc.player,1);ApplyMute();Status(L"VLC did not resume for scrubbing. Try Play or select the clip again.");return;}
   if(s==4)vlc.libvlc_media_player_set_pause(vlc.player,0);return;
  }
  if(s==3&&pendingSeek&&now-lastSeekAt>=SEEK_INTERVAL){
   ApplyMute();
   // Leave room for live decoding near EOF; the final paused seek uses the exact requested time.
   Ms liveTarget=std::min(wanted,std::max<Ms>(0,duration-250));
   vlc.libvlc_media_player_set_time(vlc.player,liveTarget);lastSeekAt=now;pendingSeek=false;scrubPhaseAt=now;
  }
  if(!dragging&&!pendingSeek&&now-lastSeekAt>=LIVE_SETTLE&&s==3){
   if(restorePlaying){FinishScrub();}
   else {vlc.libvlc_media_player_set_pause(vlc.player,1);scrub=ScrubPhase::Pausing;scrubPhaseAt=now;}
  }
 }else if(scrub==ScrubPhase::Pausing){
  if(s==4){vlc.libvlc_media_player_set_time(vlc.player,wanted);scrub=ScrubPhase::Final;scrubPhaseAt=now;}
  else if(s==5||s==6){scrub=ScrubPhase::Live;pendingSeek=true;}
  else if(now-scrubPhaseAt>=PAUSE_TIMEOUT){LogSeekIssue(L"pause acknowledgement timeout",s,vlc.libvlc_media_player_get_time(vlc.player),now-scrubPhaseAt);vlc.libvlc_media_player_set_pause(vlc.player,1);FinishScrub();Status(L"Seek settling timed out; check the displayed frame.");}
 }else if(scrub==ScrubPhase::Final){
  if(now-scrubPhaseAt>=FINAL_SETTLE){Ms actual=vlc.libvlc_media_player_get_time(vlc.player);FinishScrub();if(actual<0||actual<wanted-250||actual>wanted+250){LogSeekIssue(L"final position not confirmed",s,actual,now-scrubPhaseAt);Status(L"Seek position not confirmed by VLC; check the displayed frame.");}}
 }
 if(scrub==ScrubPhase::Idle&&!dragging&&!opening){Ms t=vlc.libvlc_media_player_get_time(vlc.player);if(s==6)position=duration;else if(t>=0){position=std::clamp<Ms>(t,0,duration);if(clipVideoLimited&&s==3&&t>=duration){vlc.libvlc_media_player_set_pause(vlc.player,1);}}}
 const wchar_t* playText=(scrub!=ScrubPhase::Idle?restorePlaying:s==3)?L"Pause":L"Play";
 wchar_t oldText[16]{};GetWindowTextW(playBtn,oldText,16);if(std::wcscmp(oldText,playText)!=0)Text(playBtn,playText);RefreshClock();
}
static void ApplyHistory(bool redo){
 const auto* s=editHistory.Peek(redo);
 if(!s||rendering||queueGesture||dragging)return;
 if(!s->order.empty()){
  try{
   auto label=editHistory.Label(redo);
   if(redo)ApplyOrder(s->order,s->newMode);
   else ApplyOrder(ordering::Inverse(s->order),s->oldMode);
   editHistory.Commit(redo);FinishOrder();Status(label);
  }catch(...){Status(L"Could not restore queue order.");}
  return;
 }
 auto target=std::find(paths.begin(),paths.end(),s->path);
 if(target==paths.end())return;
 const int row=int(target-paths.begin());
 auto restored=redo?s->after:s->before;
 // A duration correction is authoritative. Never reinstate a past end time.
 if(restored.length!=plans[row].length&&!ConstrainPlan(restored,plans[row].length)){
  Status(L"Recording duration changed. Cannot safely restore this edit.");return;
 }
 if(current==row&&haveClip&&!opening&&duration>0&&duration!=restored.length){
  Status(L"Verify the clip duration before restoring edits.");return;
 }
 if(s->bufferChange){
  defaultGapBuffer=redo?s->newDefault:s->oldDefault;
  SavePref(L"GapBufferSeconds",std::to_wstring(defaultGapBuffer/1000));
 }
 plans[row]=std::move(restored);
 const bool advance=redo&&s->advance&&row+1<int(paths.size());
 const auto label=editHistory.Label(redo);
 editHistory.Commit(redo);
 finalized=false;MarkSessionDirty();
 if(advance)LoadClip(row+1);
 else if(current!=row)LoadClip(row,s->position,false);
 else{RefreshPlan();Enable();}
 Status(label+L"  |  "+Name(paths[row]));
}
static const wchar_t* ActionName(int id){
 switch(id){
 case ID_ARRIVE:return L"Mark Arrival";
 case ID_DEPART:return L"Mark Departure";
 case ID_GAPSTART:return L"Mark Gap Start";
 case ID_GAPEND:return L"Mark Gap End";
 case ID_NEWGAP:return L"New Gap";
 case ID_REMOVEGAP:return L"Remove Gap";
 case ID_RESET:return L"Reset Changes";
 case ID_BUFFER:return L"Change Buffer";
 case ID_ACCEPT:return L"Accept Recording";
 case ID_EXCLUDE:return L"Exclude Recording";
 case ID_UNDO:return L"Reopen Recording";
 default:return L"Edit";
 }
}
static void EditCommand(int id){
 if(rendering)return;
 auto p=Plan();if(!p)return;
 edits::Step step;
 step.before=*p;step.path=paths[current];step.position=position;step.action=ActionName(id);
 step.oldDefault=defaultGapBuffer;step.bufferChange=id==ID_BUFFER;
 auto record=[&](){
  if(edits::Same(step.before,*p))return false;
  step.after=*p;step.newDefault=defaultGapBuffer;
  step.advance=(id==ID_ACCEPT||id==ID_EXCLUDE)&&current+1<int(paths.size());
  editHistory.Push(std::move(step));finalized=false;MarkSessionDirty();return true;
 };
 if(id==ID_UNDO){
  if(p->state!=EditPlan::State::Pending){p->Changed();record();RefreshPlan();Enable();Status(L"Recording reopened. Draft preserved.");}
  return;
 }
 if(!haveClip||opening||!seekable||duration<=0||p->length!=duration)return;
 // The playhead is the requested position during a pending seek.
 Ms t=std::clamp<Ms>(position,0,duration);bool ok=true;
 switch(id){
 case ID_ARRIVE:ok=p->MarkArrival(t);break;
 case ID_DEPART:ok=p->MarkDeparture(t);break;
 case ID_GAPSTART:ok=p->GapStart(t);break;
 case ID_GAPEND:ok=(p->active>=0||p->gaps.size()<MAX_PROJECT_GAPS)&&p->GapEnd(t);break;
 case ID_NEWGAP:if(p->active>=0||p->pending>=0)p->NewGap();break;
 case ID_REMOVEGAP:if(p->active>=0&&p->active<int(p->gaps.size())){p->gaps.erase(p->gaps.begin()+p->active);p->active=-1;p->pending=-1;p->Changed();}else ok=false;break;
 case ID_RESET:if(p->arrival>=0||p->departure>=0||p->pending>=0||!p->gaps.empty()||p->state!=EditPlan::State::Pending)p->Reset();break;
 case ID_BUFFER:{int n=int(SendMessageW(bufferBox,CB_GETCURSEL,0,0));if(n<0||n>5){ok=false;break;}Ms value=Ms(n)*1000;if(p->buffer==value){defaultGapBuffer=value;SavePref(L"GapBufferSeconds",std::to_wstring(n));return;}ok=p->SetBuffer(value);if(ok){defaultGapBuffer=value;SavePref(L"GapBufferSeconds",std::to_wstring(n));}break;}
 case ID_GAPSELECT:{int n=int(SendMessageW(gapBox,CB_GETCURSEL,0,0));if(n>=0&&n<=int(p->gaps.size())&&p->pending<0){p->active=n-1;}else ok=false;break;}
 case ID_ACCEPT:case ID_EXCLUDE:
  if(id==ID_ACCEPT&&(p->Segments().empty()||p->pending>=0)){Status(L"Finish or reset the pending gap before accepting.");return;}
  p->state=id==ID_ACCEPT?EditPlan::State::Approved:EditPlan::State::Excluded;p->touched=true;record();RefreshPlan();Enable();
  if(current+1<int(paths.size()))LoadClip(current+1);else Status((ReadyToFinalize()||ReadyToCompile())?L"All recordings reviewed. Finalize batch or compile video when ready.":L"End of queue. Review pending recordings and select FFmpeg/output folder.");return;
 default:return;
 }
 if(ok){
  if(id==ID_GAPSELECT){if(step.before.active!=p->active)MarkSessionDirty();}
  else record();
 }
 RefreshPlan();Enable();Status(ok?L"Plan updated. Accept (Enter), Exclude (X), Undo (Ctrl+Z) or Redo (Ctrl+Y).":L"Invalid boundary or empty plan. Adjust the marker or reset changes.");
}
// Owner-drawn action buttons: keep native click/focus handling and honor high contrast.
// Use mirrored GDI curves so the arrows do not depend on a symbol font.
static void DrawHistoryButton(const DRAWITEMSTRUCT& d){
 auto dc=d.hDC;int saved=SaveDC(dc);
 RECT r=d.rcItem;
 bool disabled=(d.itemState&ODS_DISABLED)!=0,down=(d.itemState&ODS_SELECTED)!=0;
 bool dark=theme::Dark();
 COLORREF ink=dark?(disabled?theme::Muted:theme::Text):GetSysColor(disabled?COLOR_GRAYTEXT:COLOR_BTNTEXT);
 if(dark){
  theme::Fill(dc,r,disabled?theme::Field:down?theme::Selection:theme::Button);
  theme::Frame(dc,r,disabled?theme::DisabledBorder:theme::Border);
 }else DrawFrameControl(dc,&r,DFC_BUTTON,DFCS_BUTTONPUSH|(down?DFCS_PUSHED:0)|(disabled?DFCS_INACTIVE:0));
 if(down)OffsetRect(&r,1,1);
 bool showText=r.right-r.left>=62;
 int x=showText?r.left+15:(r.left+r.right)/2,y=(r.top+r.bottom)/2;
 int sign=d.CtlID==ID_EDIT_UNDO?1:-1;
 auto pt=[&](int a,int b)->POINT{return {x+sign*a,y+b};};
 POINT curve[]={pt(-6,4),pt(-1,11),pt(7,7),pt(7,0),pt(7,-7),pt(-1,-10),pt(-6,-4)};
 POINT head[]={pt(-7,-9),pt(-7,-2),pt(0,-2)};
 auto pen=CreatePen(PS_SOLID,2,ink);auto brush=CreateSolidBrush(ink);
 SelectObject(dc,pen);PolyBezier(dc,curve,7);
 SelectObject(dc,GetStockObject(NULL_PEN));SelectObject(dc,brush);Polygon(dc,head,3);
 if(showText){
  RECT text=r;text.left+=24;text.right-=3;
  SelectObject(dc,font);SetTextColor(dc,ink);SetBkMode(dc,TRANSPARENT);
  DrawTextW(dc,sign==1?L"Undo":L"Redo",-1,&text,DT_CENTER|DT_SINGLELINE|DT_VCENTER);
 }
 if((d.itemState&ODS_FOCUS)&&!(d.itemState&ODS_NOFOCUSRECT)){InflateRect(&r,-3,-3);DrawFocusRect(dc,&r);}
 RestoreDC(dc,saved);DeleteObject(pen);DeleteObject(brush);
}
static void DrawReviewButton(const DRAWITEMSTRUCT& d){
 const int saved=SaveDC(d.hDC);
 RECT r=d.rcItem;
 const bool disabled=(d.itemState&(ODS_DISABLED|ODS_GRAYED))!=0||!IsWindowEnabled(d.hwndItem);
 const bool pressed=(d.itemState&ODS_SELECTED)!=0;
 const bool accept=d.CtlID==ID_ACCEPT;
 HIGHCONTRASTW hc{};hc.cbSize=sizeof(hc);
 const bool highContrast=SystemParametersInfoW(SPI_GETHIGHCONTRAST,sizeof(hc),&hc,0)&&(hc.dwFlags&HCF_HIGHCONTRASTON);
 const bool systemColors=disabled||highContrast;
 COLORREF bg=systemColors?GetSysColor(pressed&&!disabled?COLOR_HIGHLIGHT:COLOR_BTNFACE):
     (accept?(pressed?RGB(26,88,55):RGB(38,122,76)):(pressed?RGB(112,39,42):RGB(161,54,58)));
 COLORREF fg=disabled?GetSysColor(COLOR_GRAYTEXT):highContrast?GetSysColor(pressed?COLOR_HIGHLIGHTTEXT:COLOR_BTNTEXT):RGB(255,255,255);
 COLORREF border=systemColors?GetSysColor(COLOR_BTNSHADOW):(accept?RGB(23,79,49):RGB(106,33,36));
 if(disabled&&theme::Dark()){bg=theme::Field;fg=theme::Muted;border=theme::DisabledBorder;}
 HBRUSH fill=CreateSolidBrush(bg);if(fill){FillRect(d.hDC,&r,fill);DeleteObject(fill);}
 HBRUSH edge=CreateSolidBrush(border);if(edge){FrameRect(d.hDC,&r,edge);DeleteObject(edge);}
 if(font)SelectObject(d.hDC,font);
 SetBkMode(d.hDC,TRANSPARENT);SetTextColor(d.hDC,fg);
 wchar_t label[128]{};GetWindowTextW(d.hwndItem,label,static_cast<int>(sizeof(label)/sizeof(label[0])));
 RECT text=r;InflateRect(&text,-4,-2);if(pressed&&!disabled)OffsetRect(&text,1,1);
 DrawTextW(d.hDC,label,-1,&text,DT_SINGLELINE|DT_CENTER|DT_VCENTER|DT_NOPREFIX|DT_END_ELLIPSIS);
 if(!disabled&&(d.itemState&ODS_FOCUS)&&!(d.itemState&ODS_NOFOCUSRECT)){RECT focus=r;InflateRect(&focus,-4,-4);DrawFocusRect(d.hDC,&focus);}
 if(saved)RestoreDC(d.hDC,saved);
}
static void DrawOrderButton(const DRAWITEMSTRUCT& d){
 auto dc=d.hDC;auto save=SaveDC(dc);RECT r=d.rcItem;
 int id=d.CtlID;
 bool active=id==ID_ORDER_NAME+int(ordering::Column(queueMode));
 bool dark=theme::Dark(),disabled=(d.itemState&ODS_DISABLED)!=0;
 bool pressed=(d.itemState&ODS_SELECTED)!=0;
 auto bg=dark?(disabled?theme::Field:active||pressed?theme::Selection:theme::Button):
             GetSysColor(active||pressed?COLOR_HIGHLIGHT:COLOR_BTNFACE);
 auto ink=dark?(disabled?theme::Muted:theme::Text):GetSysColor(disabled?COLOR_GRAYTEXT:active||pressed?COLOR_HIGHLIGHTTEXT:COLOR_BTNTEXT);
 theme::Fill(dc,r,bg);theme::Frame(dc,r,dark?(active?theme::Accent:theme::Border):GetSysColor(COLOR_BTNSHADOW));
 int x=(r.left+r.right)/2,y=(r.top+r.bottom)/2;
 HPEN pen=CreatePen(PS_SOLID,2,ink);SelectObject(dc,pen);SelectObject(dc,GetStockObject(NULL_BRUSH));
 const bool sortButton=id==ID_ORDER_NAME||id==ID_ORDER_DATE;
 if(sortButton&&active){
  int cx=r.right-8,dir=ordering::Descending(queueMode)?1:-1;
  POINT triangle[]={{cx-4,y-2*dir},{cx+4,y-2*dir},{cx,y+3*dir}};
  auto marker=CreateSolidBrush(ink);
  auto oldBrush=SelectObject(dc,marker);auto oldPen=SelectObject(dc,GetStockObject(NULL_PEN));
  Polygon(dc,triangle,3);SelectObject(dc,oldPen);SelectObject(dc,oldBrush);DeleteObject(marker);
  x-=5;
 }
 if(id==ID_ORDER_NAME){
  SetBkMode(dc,TRANSPARENT);SetTextColor(dc,ink);SelectObject(dc,font);
  RECT label=r;if(active)label.right-=10;
  DrawTextW(dc,L"A",-1,&label,DT_CENTER|DT_VCENTER|DT_SINGLELINE);
 }else if(id==ID_ORDER_DATE){
  Rectangle(dc,x-7,y-5,x+8,y+7);MoveToEx(dc,x-7,y-1,nullptr);LineTo(dc,x+7,y-1);
  for(int i:{-4,4}){MoveToEx(dc,x+i,y-7,nullptr);LineTo(dc,x+i,y-3);}
 }else if(id==ID_ORDER_MANUAL){
  Ellipse(dc,x-7,y-7,x+8,y+8);MoveToEx(dc,x-5,y+5,nullptr);LineTo(dc,x+5,y-5);
 }else{
  int dir=id==ID_ORDER_UP?-1:1;
  MoveToEx(dc,x,y-6*dir,nullptr);LineTo(dc,x,y+6*dir);
  MoveToEx(dc,x-5,y+dir,nullptr);LineTo(dc,x,y+6*dir);LineTo(dc,x+5,y+dir);
 }
 if((d.itemState&ODS_FOCUS)&&!(d.itemState&ODS_NOFOCUSRECT)){InflateRect(&r,-3,-3);DrawFocusRect(dc,&r);}
 RestoreDC(dc,save);DeleteObject(pen);
}
static void DrawQueue(const DRAWITEMSTRUCT& d){
 if(d.itemID==UINT(-1)||d.itemID>=paths.size())return;
 auto& p=plans[d.itemID];bool selected=(d.itemState&ODS_SELECTED)!=0;
 COLORREF c=RGB(90,90,90);std::wstring mark=L"o ";
 if(p.state==EditPlan::State::Excluded){c=RGB(176,40,40);mark=L"X ";}else if(p.state==EditPlan::State::Approved){if(p.Full()){c=RGB(22,120,63);mark=L"+ ";}else{c=RGB(156,108,0);mark=L"~ ";}}
 bool dark=theme::Dark();
 if(dark)c=p.state==EditPlan::State::Excluded?RGB(255,137,137):
   p.state==EditPlan::State::Approved?(p.Full()?RGB(108,222,153):RGB(255,205,100)):theme::Text;
 RECT r=d.rcItem;if(dark)theme::Fill(d.hDC,r,selected?theme::Selection:theme::Field);
 else FillRect(d.hDC,&r,GetSysColorBrush(selected?COLOR_HIGHLIGHT:COLOR_WINDOW));RECT stripe=r;stripe.right=stripe.left+4;HBRUSH b=CreateSolidBrush(c);FillRect(d.hDC,&stripe,b);DeleteObject(b);r.left+=8;
 if(queueMode==ordering::Mode::Manual){
  for(int i:{5,8,11}){
   RECT grip{8,d.rcItem.top+i,14,d.rcItem.top+i+1};
   theme::Fill(d.hDC,grip,selected?(dark?theme::Text:GetSysColor(COLOR_HIGHLIGHTTEXT)):c);
  }
  r.left+=11;
  if(dropLine==int(d.itemID)||(dropLine==int(paths.size())&&d.itemID+1==paths.size())){
   RECT bar=d.rcItem;if(dropLine==int(d.itemID))bar.bottom=bar.top+2;else bar.top=bar.bottom-2;
   theme::Fill(d.hDC,bar,dark?theme::Accent:GetSysColor(COLOR_HIGHLIGHT));
  }
 }
 SetBkMode(d.hDC,TRANSPARENT);SetTextColor(d.hDC,selected?(dark?theme::Text:GetSysColor(COLOR_HIGHLIGHTTEXT)):c);if(int(d.itemID)==current&&(!selected||QueueCount()>1))mark=L"> "+mark;auto text=mark+(d.itemID<previouslyFinalized.size()&&previouslyFinalized[d.itemID]?std::wstring(L"[H] "):std::wstring())+std::to_wstring(d.itemID+1)+L". "+Name(paths[d.itemID]);DrawTextW(d.hDC,text.c_str(),-1,&r,DT_SINGLELINE|DT_VCENTER|DT_END_ELLIPSIS|DT_NOPREFIX);if(d.itemState&ODS_FOCUS)DrawFocusRect(d.hDC,&d.rcItem);
}
static Ms MouseTime(HWND h,LPARAM l){RECT r{};GetClientRect(h,&r);int x=static_cast<short>(LOWORD(l));return Ms(double(std::clamp(x-8,0,std::max(1,int(r.right)-16)))*duration/std::max(1,int(r.right)-16));}
static LRESULT CALLBACK TimelineProc(HWND h,UINT m,WPARAM w,LPARAM l){switch(m){
 case WM_LBUTTONDOWN:if(!IsWindowEnabled(h))return 0;SetFocus(mainWnd);SetCapture(h);dragging=true;Seek(MouseTime(h,l),true);return 0;
 case WM_MOUSEMOVE:if(dragging)Seek(MouseTime(h,l),false);return 0;
 case WM_LBUTTONUP:if(dragging){Seek(MouseTime(h,l),true);dragging=false;ReleaseCapture();}return 0;
 case WM_CAPTURECHANGED:if(dragging){dragging=false;pendingSeek=true;}return 0;
 case WM_ERASEBKGND:return 1;
 case WM_PAINT:{PAINTSTRUCT ps{};HDC dc=BeginPaint(h,&ps);RECT r{};GetClientRect(h,&r);HDC mem=CreateCompatibleDC(dc);HBITMAP bm=CreateCompatibleBitmap(dc,std::max(1,int(r.right)),std::max(1,int(r.bottom)));HGDIOBJ old=SelectObject(mem,bm);FillRect(mem,&r,theme::Dark()?theme::GetBrushes().bg:GetSysColorBrush(COLOR_WINDOW));RECT bar{8,5,std::max(9,int(r.right)-8),25};HBRUSH b=CreateSolidBrush(duration?RGB(111,72,66):RGB(160,160,160));FillRect(mem,&bar,b);DeleteObject(b);
 if(duration>0){if(auto p=Plan()){auto px=[&](Ms t){return 8+int(double(std::clamp<Ms>(t,0,duration))/duration*(bar.right-8));};if(p->state!=EditPlan::State::Excluded){HBRUSH green=CreateSolidBrush(RGB(38,124,91));for(auto s:p->Segments()){RECT q{px(s.a),5,px(s.b),25};FillRect(mem,&q,green);}DeleteObject(green);}auto marker=[&](Ms t,COLORREF c){if(t<0)return;HPEN pen=CreatePen(PS_SOLID,2,c);auto op=SelectObject(mem,pen);int x=px(t);MoveToEx(mem,x,3,nullptr);LineTo(mem,x,29);SelectObject(mem,op);DeleteObject(pen);};marker(p->arrival,RGB(70,190,235));marker(p->departure,RGB(255,206,93));marker(p->pending,RGB(70,190,235));for(auto g:p->gaps){marker(g.a,RGB(70,190,235));marker(g.b,RGB(255,206,93));}}}SetBkMode(mem,TRANSPARENT);SelectObject(mem,font);if(theme::Dark()){SetTextColor(mem,theme::Text);SelectObject(mem,GetStockObject(DC_PEN));SetDCPenColor(mem,theme::Muted);}else SetTextColor(mem,GetSysColor(COLOR_WINDOWTEXT));if(duration>0){for(Ms t=0;t<=duration;t+=5000){int x=8+int(double(t)/duration*(bar.right-8));MoveToEx(mem,x,26,nullptr);LineTo(mem,x,31);auto txt=std::to_wstring(t/1000)+L"s";TextOutW(mem,std::min(x,std::max(0,int(r.right)-30)),32,txt.c_str(),int(txt.size()));}int x=8+int(double(position)/duration*(bar.right-8));HPEN pen=CreatePen(PS_SOLID,3,RGB(255,255,255));HGDIOBJ op=SelectObject(mem,pen);MoveToEx(mem,x,5,nullptr);LineTo(mem,x,25);SelectObject(mem,op);DeleteObject(pen);}BitBlt(dc,0,0,r.right,r.bottom,mem,0,0,SRCCOPY);SelectObject(mem,old);DeleteObject(bm);DeleteDC(mem);EndPaint(h,&ps);return 0;}}
 return DefWindowProcW(h,m,w,l);}
// Batch child positioning; avoid painting controls while other controls still occupy old rectangles.
static void RefreshLayoutPaint(bool immediate=false){
 if(!mainWnd||IsIconic(mainWnd))return;
 RedrawWindow(mainWnd,nullptr,nullptr,RDW_INVALIDATE|RDW_ERASE|RDW_FRAME|RDW_ALLCHILDREN|(immediate?RDW_UPDATENOW:0));
}
static void Layout(){
 if(!mainWnd||!queue)return;
 RECT r{};GetClientRect(mainWnd,&r);int W=r.right,H=r.bottom;
 int right=std::clamp(W/4,255,360),left=std::max(100,W-right-30),qx=left+20;
 struct Placement{HWND h;int x,y,w,ht;};
 std::vector<Placement> placements;placements.reserve(48);
 auto mv=[&](HWND h,int x,int y,int w,int ht){if(h)placements.push_back({h,x,y,std::max(1,w),std::max(1,ht)});};
 mv(filesBtn,10,10,125,30);mv(sourceLabel,145,16,std::max(100,W-327),22);mv(vlcBtn,W-172,10,135,30);mv(vlcStatus,W-34,10,24,30);mv(outBtn,10,48,125,30);mv(outLabel,145,54,W-452,24);mv(openOutputBtn,W-295,48,115,30);mv(ffBtn,W-172,48,135,30);mv(ffStatus,W-34,48,24,30);mv(sessionNewBtn,10,84,125,28);mv(sessionOpenBtn,145,84,125,28);mv(sessionSaveBtn,280,84,125,28);mv(statsBtn,415,84,125,28);mv(statsLabel,550,88,W-570,22);mv(clipLabel,10,124,left,24);mv(queueLabel,qx,148,right,20);
 // Two wider sort buttons reserve space for a direction triangle.
 int orderX=qx+right-246;
 for(int i=0;i<5;++i){
  int width=i<2?38:28;
  mv(orderButtons[i],orderX,120,width,26);
  orderX+=width+(i==2?10:4);
 }
 mv(queueAddBtn,qx+right-60,120,28,26);mv(queueRemoveBtn,qx+right-28,120,28,26);
 int vh=std::max(100,H-456);mv(video,10,150,left,vh);mv(timeline,10,156+vh,left,55);mv(clockLabel,10,213+vh,left,22);mv(prevBtn,10,238+vh,90,29);mv(backBtn,106,238+vh,65,29);mv(frameBackBtn,177,238+vh,85,29);mv(playBtn,268,238+vh,90,29);mv(frameForwardBtn,364,238+vh,85,29);mv(fwdBtn,455,238+vh,65,29);mv(nextBtn,526,238+vh,90,29);mv(muteBtn,622,238+vh,80,29);int y=274+vh;mv(arriveBtn,10,y,93,28);mv(departBtn,109,y,101,28);mv(gapStartBtn,216,y,93,28);mv(gapEndBtn,315,y,93,28);mv(newGapBtn,414,y,83,28);mv(resetBtn,503,y,110,28);// Fit the same row down to the existing minimum window width.
 const int buttonWidth=left>=865?68:32;
 const int removeWidth=std::min(105,left+10-619-12-2*buttonWidth);
 mv(removeGapBtn,619,y,removeWidth,28);
 mv(historyUndoBtn,625+removeWidth,y,buttonWidth,28);
 mv(historyRedoBtn,631+removeWidth+buttonWidth,y,buttonWidth,28);
 mv(bufferLabel,10,y+36,50,24);mv(bufferBox,62,y+32,65,180);mv(gapLabel,140,y+36,70,24);mv(gapBox,211,y+32,120,200);mv(planLabel,340,y+36,left-330,22);
 mv(acceptBtn,10,y+72,151,29);mv(excludeBtn,167,y+72,140,29);mv(undoBtn,313,y+72,110,29);mv(finalizeBtn,429,y+72,119,29);mv(compileBtn,554,y+72,112,29);mv(cancelBtn,672,y+72,82,29);mv(encoderBox,10,y+108,172,140);mv(workersBox,188,y+108,115,140);mv(qualityBox,310,y+108,187,180);mv(customBox,504,y+108,65,22);mv(customLabel,575,y+111,38,19);mv(renderBar,619,y+111,left-609,19);mv(queue,qx,169,right,H-209);mv(statusLabel,10,H-27,W-20,24);
 constexpr UINT flags=SWP_NOZORDER|SWP_NOACTIVATE|SWP_NOREDRAW|SWP_NOCOPYBITS;
 HDWP batch=BeginDeferWindowPos(static_cast<int>(placements.size()));
 if(batch){
  for(const auto& p:placements){batch=DeferWindowPos(batch,p.h,nullptr,p.x,p.y,p.w,p.ht,flags);if(!batch)break;}
 }
 bool applied=batch&&EndDeferWindowPos(batch);
 if(!applied){for(const auto& p:placements)SetWindowPos(p.h,nullptr,p.x,p.y,p.w,p.ht,flags);}
 UpdateQueueHeading();
 // Include owner-drawn buttons and dependency indicators despite WS_CLIPCHILDREN.
 RefreshLayoutPaint();
}
static void ChooseFFmpeg(){auto v=Pick(true,ffDir,L"Select the folder containing ffmpeg.exe and ffprobe.exe");if(v.empty())return;auto dir=v.front();std::error_code ec;if(!fs::is_regular_file(fs::path(dir)/L"ffmpeg.exe",ec)||!fs::is_regular_file(fs::path(dir)/L"ffprobe.exe",ec)){theme::Message(mainWnd,L"Both ffmpeg.exe and ffprobe.exe must be in the selected folder.",L"FFmpeg folder",MB_OK|MB_ICONWARNING);return;}ffDir=dir;SavePref(L"FFmpegDir",ffDir);RefreshFF();RequestSample();if(haveClip&&current>=0)LoadClip(current,position);Enable();Status(L"FFmpeg and FFprobe found: "+ffDir+L" (runtime checked at finalization).");}
// Runtime-created native dialog: no changes to the .rc or Visual Studio project.
enum {CD_FILE=501,CD_BROWSE,CD_H264,CD_HEVC,CD_AV1,CD_RATE,CD_WORKERS,CD_OPEN,CD_CLOSE,CD_DATES,CD_AUDIO,CD_FADE,CD_ESTIMATE,CD_CUDA,CD_CHANNELS,CD_PRESET};
struct CompileDialogData {DateFades dateRule=DateFades::Filename;bool usedModified=false;CompileOptions options;int64_t frames=0;size_t clips=0,segments=0,excluded=0;std::wstring rates[3];};
static std::wstring WindowText(HWND h){int n=GetWindowTextLengthW(h);std::wstring s(size_t(n)+1,L'\0');GetWindowTextW(h,s.data(),n+1);s.resize(size_t(n));return s;}
static std::wstring DefaultCompileRate(int c){return c==0?L"6":c==1?L"4":L"3";}
static int PrefInt(const wchar_t* key,int fallback,int lo,int hi){try{auto s=ReadPref(key);size_t n=0;int v=std::stoi(s,&n);if(n==s.size()&&v>=lo&&v<=hi)return v;}catch(...){}return fallback;}
static std::wstring CompileRatePref(int c){return L"CompileRate"+std::to_wstring(c);}
static std::wstring CompileFilename(const CompileSpec& s){
 // Never suggest a partial date range when some approved dates are unknown.
 if(std::any_of(s.jobs.begin(),s.jobs.end(),[](const auto& job){return job.date.empty();})){
  auto stem=fs::path(s.session).stem().wstring();
  return (stem.empty()?std::wstring(L"TrailCamCompilation"):stem)+L".mp4";
 }
 auto first=s.jobs.front().date,last=first;
 for(auto& job:s.jobs){first=std::min(first,job.date);last=std::max(last,job.date);}
 if(first!=last)return L"TrailCam"+first+L"_to_"+last+L".mp4";
 static const wchar_t* months[]={L"January",L"February",L"March",L"April",L"May",L"June",L"July",L"August",L"September",L"October",L"November",L"December"};return std::wstring(L"TrailCam")+months[std::stoi(first.substr(5,2))-1]+first.substr(0,4)+L"_"+first.substr(8,2)+L".mp4";
}
static std::wstring PickCompileFile(HWND owner,const std::wstring& initial){
 ComPtr<IFileSaveDialog> dlg;if(FAILED(CoCreateInstance(CLSID_FileSaveDialog,nullptr,CLSCTX_INPROC_SERVER,IID_PPV_ARGS(&dlg))))return {};
 FILEOPENDIALOGOPTIONS opts{};dlg->GetOptions(&opts);dlg->SetOptions((opts&~FOS_OVERWRITEPROMPT)|FOS_FORCEFILESYSTEM|FOS_PATHMUSTEXIST|FOS_NOCHANGEDIR|FOS_NOTESTFILECREATE);COMDLG_FILTERSPEC spec[]={{L"MP4 video (*.mp4)",L"*.mp4"}};dlg->SetFileTypes(1,spec);dlg->SetDefaultExtension(L"mp4");dlg->SetTitle(L"Choose a new compiled video file");auto p=fs::path(initial);dlg->SetFileName(p.filename().c_str());ComPtr<IShellItem> folder;if(SUCCEEDED(SHCreateItemFromParsingName(p.parent_path().c_str(),nullptr,IID_PPV_ARGS(&folder))))dlg->SetFolder(folder.Get());if(FAILED(dlg->Show(owner)))return {};ComPtr<IShellItem> item;PWSTR raw=nullptr;if(FAILED(dlg->GetResult(&item))||FAILED(item->GetDisplayName(SIGDN_FILESYSPATH,&raw)))return {};std::wstring result=raw;CoTaskMemFree(raw);return result;
}
static HWND CompileControl(HWND d,const wchar_t* cls,const wchar_t* text,DWORD style,int id,int x,int y,int w,int h,DWORD ex=0){RECT r{x,y,x+w,y+h};MapDialogRect(d,&r);auto c=CreateWindowExW(ex,cls,text,theme::ControlStyle(cls,style)|WS_CHILD|WS_VISIBLE,r.left,r.top,r.right-r.left,r.bottom-r.top,d,reinterpret_cast<HMENU>(static_cast<INT_PTR>(id)),inst,nullptr);if(!c)throw std::runtime_error("Could not create compilation dialog control");SendMessageW(c,WM_SETFONT,SendMessageW(d,WM_GETFONT,0,0),TRUE);return c;}
static void CompileEstimate(HWND d,const CompileDialogData& data){auto rate=ParseCustomMbps(WindowText(GetDlgItem(d,CD_RATE)));std::wstring value=L"Estimated output: enter a valid bitrate";bool valid=rate>=100000&&rate<=CompileMaxRate(data.options.codec);if(valid){wchar_t b[100]{};swprintf_s(b,L"Estimated output: %.3f GB (video + audio; actual varies)",double(rate+192000)*double(data.frames)*1001/30000/8e9);value=b;}Text(GetDlgItem(d,CD_ESTIMATE),value);EnableWindow(GetDlgItem(d,IDOK),valid);}
static void DateFadeTip(HWND dialog,HWND check,const wchar_t* note){
 auto tip=CreateWindowExW(WS_EX_TOPMOST,TOOLTIPS_CLASSW,nullptr,WS_POPUP|TTS_ALWAYSTIP|TTS_NOPREFIX,
                          CW_USEDEFAULT,CW_USEDEFAULT,CW_USEDEFAULT,CW_USEDEFAULT,dialog,nullptr,inst,nullptr);
 if(!tip)return; // the reason also appears in the dialog
 TOOLINFOW t{};t.cbSize=sizeof(t);t.hwnd=dialog;t.uFlags=TTF_SUBCLASS;
 if(IsWindowEnabled(check)){t.uFlags|=TTF_IDISHWND;t.uId=reinterpret_cast<UINT_PTR>(check);}
 else{
  t.uId=CD_DATES;GetWindowRect(check,&t.rect);
  MapWindowPoints(nullptr,dialog,reinterpret_cast<POINT*>(&t.rect),2);
 }
 t.lpszText=const_cast<LPWSTR>(note);
 SendMessageW(tip,TTM_SETMAXTIPWIDTH,0,400);
 SendMessageW(tip,TTM_ADDTOOLW,0,reinterpret_cast<LPARAM>(&t));
 theme::ApplyControl(tip);
}
static INT_PTR CALLBACK CompileDialogProc(HWND d,UINT m,WPARAM w,LPARAM l){
 LRESULT value{};
 if(theme::ParentMessage(d,m,w,l,value))
  return m>=WM_CTLCOLORMSGBOX&&m<=WM_CTLCOLORSTATIC?value:TRUE;
 if(m==WM_SETTINGCHANGE||m==WM_SYSCOLORCHANGE){theme::ApplyWindow(d);return TRUE;}
 auto data=reinterpret_cast<CompileDialogData*>(GetWindowLongPtrW(d,DWLP_USER));
 try{
 if(m==WM_INITDIALOG){data=reinterpret_cast<CompileDialogData*>(l);SetWindowLongPtrW(d,DWLP_USER,reinterpret_cast<LONG_PTR>(data));auto& o=data->options;
  auto label=[&](const std::wstring& t,int x,int y,int width,int height=12){return CompileControl(d,L"STATIC",t.c_str(),SS_LEFT,-1,x,y,width,height);};
  auto check=[&](int id,const wchar_t* t,int y,bool v){int width=id==CD_CUDA?240:id==CD_DATES?210:135;CompileControl(d,L"BUTTON",t,BS_AUTOCHECKBOX|WS_TABSTOP,id,13,y,width,14);CheckDlgButton(d,id,v?BST_CHECKED:BST_UNCHECKED);};
  label(L"Output filename (new MP4; existing files are never overwritten)",9,9,270);CompileControl(d,L"EDIT",o.file.c_str(),ES_AUTOHSCROLL|WS_TABSTOP,CD_FILE,9,23,247,15,WS_EX_CLIENTEDGE);CompileControl(d,L"BUTTON",L"Browse...",BS_PUSHBUTTON|WS_TABSTOP,CD_BROWSE,260,23,53,15);
  label(L"Video codec (NVIDIA NVENC)",9,45,260);CompileControl(d,L"BUTTON",L"H.264 / AVC",BS_AUTORADIOBUTTON|WS_GROUP|WS_TABSTOP,CD_H264,13,59,95,14);CompileControl(d,L"BUTTON",L"H.265 / HEVC",BS_AUTORADIOBUTTON,CD_HEVC,13,75,95,14);CompileControl(d,L"BUTTON",L"AV1",BS_AUTORADIOBUTTON,CD_AV1,13,91,95,14);CheckRadioButton(d,CD_H264,CD_AV1,CD_H264+o.codec);
  label(L"1920 x 1080 | 29.97 FPS",157,59,150);label(L"AAC 192 kbps | 48 kHz",157,75,150);label(L"One video encoding pass",157,91,150);
  label(L"Video bitrate (Mbps)",9,113,115);CompileControl(d,L"EDIT",data->rates[o.codec].c_str(),ES_AUTOHSCROLL|WS_GROUP|WS_TABSTOP,CD_RATE,9,126,80,15,WS_EX_CLIENTEDGE);SendDlgItemMessageW(d,CD_RATE,EM_SETLIMITTEXT,7,0);label(L"Workers",157,113,100);CompileControl(d,L"COMBOBOX",L"",CBS_DROPDOWNLIST|WS_TABSTOP|WS_VSCROLL,CD_WORKERS,157,126,80,90);for(int n=1;n<=8;++n){auto t=std::to_wstring(n);SendDlgItemMessageW(d,CD_WORKERS,CB_ADDSTRING,0,reinterpret_cast<LPARAM>(t.c_str()));}SendDlgItemMessageW(d,CD_WORKERS,CB_SETCURSEL,o.workers-1,0);
  label(L"Audio channels",9,151,115);CompileControl(d,L"COMBOBOX",L"",CBS_DROPDOWNLIST|WS_TABSTOP|WS_VSCROLL,CD_CHANNELS,9,164,120,64);SendDlgItemMessageW(d,CD_CHANNELS,CB_ADDSTRING,0,reinterpret_cast<LPARAM>(L"Mono (1 channel)"));SendDlgItemMessageW(d,CD_CHANNELS,CB_ADDSTRING,0,reinterpret_cast<LPARAM>(L"Stereo (2 channels)"));SendDlgItemMessageW(d,CD_CHANNELS,CB_SETCURSEL,o.channels-1,0);
  label(L"NVENC preset",157,151,125);CompileControl(d,L"COMBOBOX",L"",CBS_DROPDOWNLIST|WS_TABSTOP|WS_VSCROLL,CD_PRESET,157,164,145,64);SendDlgItemMessageW(d,CD_PRESET,CB_ADDSTRING,0,reinterpret_cast<LPARAM>(L"P5 (Balanced)"));SendDlgItemMessageW(d,CD_PRESET,CB_ADDSTRING,0,reinterpret_cast<LPARAM>(L"P7 (Maximum Quality)"));SendDlgItemMessageW(d,CD_PRESET,CB_SETCURSEL,o.preset==7?1:0,0);
  check(CD_CUDA,L"CUDA hardware decoding (CPU fallback)",186,o.cudaDecode);
  label(L"Transitions",9,209,260);check(CD_OPEN,L"Opening fade from black",223,o.opening);check(CD_CLOSE,L"Closing fade to black",239,o.closing);
  const bool eligible=CanFadeDates(data->dateRule);
  check(CD_DATES,L"Fade through black between recording dates",255,eligible&&o.dates);
  auto dateCheck=GetDlgItem(d,CD_DATES);
  EnableWindow(dateCheck,eligible);
  auto note=DateFadeNote(data->dateRule,data->usedModified);
  DateFadeTip(d,dateCheck,note);
  check(CD_AUDIO,L"Matching audio fades",271,o.audio);
  label(L"Fade duration (each side)",9,293,115);CompileControl(d,L"COMBOBOX",L"",CBS_DROPDOWNLIST|WS_TABSTOP|WS_VSCROLL,CD_FADE,126,290,92,92);static const int fades[]={500,1000,1500,2000,3000,5000};int fi=1;for(int i=0;i<6;++i){auto t=Seconds(fades[i])+L" s";SendDlgItemMessageW(d,CD_FADE,CB_ADDSTRING,0,reinterpret_cast<LPARAM>(t.c_str()));if(fades[i]==o.fadeMs)fi=i;}SendDlgItemMessageW(d,CD_FADE,CB_SETCURSEL,fi,0);
  label(L"Estimated runtime (frame-aligned): "+Time((FrameUs(data->frames)+500)/1000),9,316,305);label(std::to_wstring(data->clips)+L" approved recordings | "+std::to_wstring(data->segments)+L" segments | "+std::to_wstring(data->excluded)+L" excluded",9,330,305);CompileControl(d,L"STATIC",L"",SS_LEFT,CD_ESTIMATE,9,344,305,12);label(note,9,357,305,21);
  CompileControl(d,L"BUTTON",L"Compile video",BS_DEFPUSHBUTTON|WS_TABSTOP|WS_GROUP,IDOK,173,379,86,17);CompileControl(d,L"BUTTON",L"Cancel",BS_PUSHBUTTON|WS_TABSTOP,IDCANCEL,263,379,50,17);CompileEstimate(d,*data);theme::ApplyWindow(d);SetFocus(GetDlgItem(d,CD_FILE));return FALSE;
 }
 if(m==WM_CLOSE){EndDialog(d,IDCANCEL);return TRUE;}if(m!=WM_COMMAND||!data)return FALSE;int id=LOWORD(w);auto& o=data->options;
 if(id==IDCANCEL){EndDialog(d,IDCANCEL);return TRUE;}
 if(id==CD_BROWSE){auto p=PickCompileFile(d,WindowText(GetDlgItem(d,CD_FILE)));if(!p.empty())Text(GetDlgItem(d,CD_FILE),p);return TRUE;}
 if(id>=CD_H264&&id<=CD_AV1&&HIWORD(w)==BN_CLICKED){data->rates[o.codec]=WindowText(GetDlgItem(d,CD_RATE));o.codec=id-CD_H264;CheckRadioButton(d,CD_H264,CD_AV1,id);Text(GetDlgItem(d,CD_RATE),data->rates[o.codec]);CompileEstimate(d,*data);return TRUE;}
 if(id==CD_RATE&&HIWORD(w)==EN_CHANGE){if(GetDlgItem(d,CD_ESTIMATE))CompileEstimate(d,*data);return TRUE;}
 if(id==IDOK){auto rate=ParseCustomMbps(WindowText(GetDlgItem(d,CD_RATE)));if(rate<100000||rate>CompileMaxRate(o.codec)){theme::Message(d,L"Enter a valid bitrate (0.1 to 40 Mbps; HEVC maximum 15 Mbps).",L"Video bitrate",MB_OK|MB_ICONWARNING);return TRUE;}auto file=fs::path(WindowText(GetDlgItem(d,CD_FILE)));if(!file.is_absolute()||!SamePath(file.extension().wstring(),L".mp4")||file.filename().empty()||!fs::is_directory(file.parent_path())||fs::exists(file)){theme::Message(d,L"Choose a new .mp4 file in an existing folder. Existing files will not be overwritten.",L"Output filename",MB_OK|MB_ICONWARNING);return TRUE;}
  auto parent=fs::canonical(file.parent_path());for(auto& p:paths)if(fs::equivalent(parent,fs::path(p).parent_path())){theme::Message(d,L"Choose a compilation output folder separate from original recordings.",L"Output folder",MB_OK|MB_ICONWARNING);return TRUE;}
  o.file=(parent/file.filename()).wstring();o.rate=rate;data->rates[o.codec]=WindowText(GetDlgItem(d,CD_RATE));o.workers=int(SendDlgItemMessageW(d,CD_WORKERS,CB_GETCURSEL,0,0))+1;int f=int(SendDlgItemMessageW(d,CD_FADE,CB_GETCURSEL,0,0));static const int fades[]={500,1000,1500,2000,3000,5000};o.fadeMs=f>=0&&f<6?fades[f]:1000;auto checked=[&](int i){return IsDlgButtonChecked(d,i)==BST_CHECKED;};o.opening=checked(CD_OPEN);o.closing=checked(CD_CLOSE);o.dates=CanFadeDates(data->dateRule)&&checked(CD_DATES);o.audio=checked(CD_AUDIO);o.cudaDecode=checked(CD_CUDA);o.channels=SendDlgItemMessageW(d,CD_CHANNELS,CB_GETCURSEL,0,0)==1?2:1;o.preset=SendDlgItemMessageW(d,CD_PRESET,CB_GETCURSEL,0,0)==1?7:5;EndDialog(d,IDOK);return TRUE;}
 }catch(const std::exception& e){std::string t=e.what();theme::Message(d,std::wstring(t.begin(),t.end()).c_str(),L"Compile video",MB_OK|MB_ICONWARNING);if(m==WM_INITDIALOG)EndDialog(d,IDCANCEL);return TRUE;}return FALSE;
}
static bool ShowCompileDialog(CompileDialogData& data){
 // Standard DLGTEMPLATE header (DWORD-aligned); controls are created on WM_INITDIALOG.
 std::vector<WORD> t;auto dw=[&](DWORD n){t.push_back(WORD(n));t.push_back(WORD(n>>16));};auto str=[&](const wchar_t* v){while(*v)t.push_back(WORD(*v++));t.push_back(0);};
 dw(WS_POPUP|WS_CAPTION|WS_SYSMENU|DS_MODALFRAME|DS_CENTER|DS_SETFONT);dw(0);t.push_back(0);t.push_back(0);t.push_back(0);t.push_back(322);t.push_back(404);t.push_back(0);t.push_back(0);str(L"Compile video");t.push_back(9);str(L"Segoe UI");
 auto r=DialogBoxIndirectParamW(inst,reinterpret_cast<const DLGTEMPLATE*>(t.data()),mainWnd,CompileDialogProc,reinterpret_cast<LPARAM>(&data));if(r==-1)throw std::runtime_error("Could not open compilation dialog");return r==IDOK;
}
static void BeginCompile(){
 if(!ReadyToCompile())return;
 try{
  if(ordering::Column(queueMode)==ordering::Mode::Date)EnsureCalendarDates(paths,fingerprints,&plans);
  CompileSpec spec;spec.session=sessionPath;
  spec.ffmpeg=(fs::path(ffDir)/L"ffmpeg.exe").wstring();spec.ffprobe=(fs::path(ffDir)/L"ffprobe.exe").wstring();
  PrepareCompileJobs(spec,paths,plans,fingerprints,queueMode);
  CompileDialogData d;d.dateRule=spec.dateRule;d.usedModified=spec.usedModified;d.frames=spec.totalFrames;d.segments=spec.jobs.size();d.clips=paths.size()-spec.excluded;d.excluded=spec.excluded;auto& o=d.options;o.codec=PrefInt(L"CompileCodec",2,0,2);o.workers=PrefInt(L"CompileWorkers",4,1,8);o.fadeMs=PrefInt(L"CompileFadeMs",1000,500,5000);o.opening=PrefInt(L"CompileOpening",1,0,1)!=0;o.closing=PrefInt(L"CompileClosing",1,0,1)!=0;o.dates=CanFadeDates(d.dateRule)&&PrefInt(L"CompileDates",1,0,1)!=0;o.audio=PrefInt(L"CompileAudio",1,0,1)!=0;o.cudaDecode=PrefInt(L"CompileCudaDecode",0,0,1)!=0;o.channels=PrefInt(L"CompileChannels",1,1,2);o.preset=PrefInt(L"CompilePreset",5,5,7)==7?7:5;
  for(int c=0;c<3;++c){d.rates[c]=ReadPref(CompileRatePref(c).c_str());auto n=ParseCustomMbps(d.rates[c]);if(!n||n>CompileMaxRate(c))d.rates[c]=DefaultCompileRate(c);}
  fs::path dir=ReadPref(L"CompileDir");std::error_code ec;if(dir.empty()||!fs::is_directory(dir,ec)){dir=fs::path(output).parent_path();if(dir.empty()||!fs::is_directory(dir,ec))dir=KnownFolder(FOLDERID_Videos);if(dir.empty()||!fs::is_directory(dir,ec))dir=fs::path(sourceDir).parent_path();if(dir.empty()||!fs::is_directory(dir,ec))dir=fs::path(paths.front()).parent_path();}o.file=(dir/CompileFilename(spec)).wstring();if(!ShowCompileDialog(d))return;
  // The modal dialog cannot reorder the queue. Keep the preview's exact jobs
  // and reapply just the selected options, then verify every original as before.
  spec.options=o;ApplyCompileFades(spec);
  spec.runId=CompileRunId(spec.session,o.file);activeCompileId=spec.runId;
  for(auto& p:spec.sources)if(!EqualFinger(p.second,Finger(p.first)))throw std::runtime_error("Source changed since review; reload the session");if(fs::exists(o.file))throw std::runtime_error("Output already exists; nothing overwritten");
  SavePref(L"CompileCodec",std::to_wstring(o.codec));SavePref(L"CompileWorkers",std::to_wstring(o.workers));SavePref(L"CompileFadeMs",std::to_wstring(o.fadeMs));SavePref(L"CompileOpening",std::to_wstring(o.opening));SavePref(L"CompileClosing",std::to_wstring(o.closing));
  // A temporary restriction must not change the next eligible compile.
  if(CanFadeDates(d.dateRule))SavePref(L"CompileDates",std::to_wstring(o.dates));
  SavePref(L"CompileAudio",std::to_wstring(o.audio));SavePref(L"CompileCudaDecode",std::to_wstring(o.cudaDecode));SavePref(L"CompileChannels",std::to_wstring(o.channels));SavePref(L"CompilePreset",std::to_wstring(o.preset));SavePref(L"CompileDir",fs::path(o.file).parent_path().wstring());for(int c=0;c<3;++c){auto n=ParseCustomMbps(d.rates[c]);if(n&&n<=CompileMaxRate(c))SavePref(CompileRatePref(c).c_str(),d.rates[c]);}
  if(vlc.player&&haveClip){ResetScrub();if(GetCapture()==timeline)ReleaseCapture();vlc.libvlc_media_player_set_pause(vlc.player,1);ApplyMute();}RecoveryTick(true);stopRender=false;renderFailed=false;renderDone=false;publishing=false;stagedCount=publishedCount=copiedCount=gpuCount=cpuCount=fallbackCount=0;compilePhase=0;completedDurationCorrections.clear();{std::lock_guard<std::mutex> lock(renderMutex);renderDetail=L"Preparing direct compilation...";renderResult.clear();}renderTotal=spec.jobs.size();renderStarted=GetTickCount64();compiling=rendering=true;SendMessageW(renderBar,PBM_SETRANGE32,0,1000);SendMessageW(renderBar,PBM_SETPOS,0,0);Enable();Status(L"Preparing direct compilation...");renderThread=std::thread(CompileBatch,std::move(spec));
 }catch(const std::exception& e){compiling=rendering=false;Enable();std::string t=e.what();theme::Message(mainWnd,std::wstring(t.begin(),t.end()).c_str(),L"Compilation could not start",MB_OK|MB_ICONWARNING);}
}
static void ApplyCompletedDurationCorrections(){
 bool changed=false;
 for(const auto& c:completedDurationCorrections){
  auto it=std::find_if(paths.begin(),paths.end(),[&](const auto& path){return SamePath(path,c.source);});if(it==paths.end())continue;
  auto i=size_t(it-paths.begin());if(i>=plans.size()||i>=fingerprints.size()||!EqualFinger(c.finger,fingerprints[i])||plans[i].length!=c.oldLength||!ConstrainPlan(plans[i],c.newLength))continue;
  changed=true;LogDurationAdjustment(c.source,c.oldLength,c.newLength);
  if(int(i)==current&&haveClip&&duration==c.oldLength){duration=c.newLength;clipVideoLimited=true;position=std::min(position,duration);wanted=std::min(wanted,duration);if(restartSeek>=0)restartSeek=std::min(restartSeek,duration-1);RefreshClock();}
 }
 completedDurationCorrections.clear();if(changed){finalized=false;MarkSessionDirty();RecoveryTick(true);}
}
static void RecordSuccessfulCompile(){
 // A separate compilation history snapshot records reviewed sources but never marks
 // the current editing session as individually finalized or overwrites its statistics.
 try{auto s=CaptureSession();if(!ParseCustomMbps(s.custom))s.custom=L"6";auto dir=HistoryDir().parent_path()/L"CompileHistory";fs::create_directories(dir);auto file=(dir/(L"Compiled-"+activeCompileId+L".tce")).wstring();if(fs::exists(file))throw std::runtime_error("History filename collision");SaveProjectAtomic(file,Utf8(EncodeSession(s)));lastCompileReport+=L"\nCompilation history saved.";try{WriteLog(HistoryDir().parent_path()/L"CompileLogs"/activeCompileId/L"summary.txt",L"History snapshot: "+file);}catch(...){lastCompileReport+=L"\nWarning: snapshot path could not be appended to summary.";}}catch(...){lastCompileReport+=L"\nWarning: video published, but compilation history could not be saved.";}try{RefreshHistory();}catch(...){}
}
static void OpenCompileLogs(){try{auto dir=HistoryDir().parent_path()/L"CompileLogs";fs::create_directories(dir);if(reinterpret_cast<INT_PTR>(ShellExecuteW(mainWnd,L"open",dir.c_str(),nullptr,nullptr,SW_SHOWNORMAL))<=32)throw std::runtime_error("Could not open compilation logs");}catch(...){theme::Message(mainWnd,L"Could not open compilation logs folder.",L"Compile logs",MB_OK|MB_ICONWARNING);}}
struct CompileHistoryRow {fs::path dir;std::wstring cells[8],output,details,session;};
struct CompileHistoryGroup {std::wstring session,cells[5],details;std::vector<size_t> attempts;};
struct CompileHistoryData {
 std::vector<CompileHistoryRow> rows;std::vector<CompileHistoryGroup> groups;
 std::vector<size_t> visible;std::wstring currentSession;
 bool allScope=false,ready=false;int group=-1,sortColumn=0;bool descending=true;
 int globalSort=1,attemptSort=0;bool globalDescending=true,attemptDescending=true;
 int returnGroup=-1;int skipped=0;
 bool GroupView()const{return allScope&&group<0;}
};
static std::wstring ReadLogFirstLine(const fs::path& p){try{std::ifstream in(p,std::ios::binary);std::string line;if(!std::getline(in,line)||line.size()>65536)return {};if(!line.empty()&&line.back()=='\r')line.pop_back();return line.empty()?L"":FromUtf8(line);}catch(...){return {};}}
static std::wstring ReadHistoryText(const fs::path& p){try{std::error_code ec;auto n=fs::file_size(p,ec);if(ec||n>1024*1024)return {};return FromUtf8(ReadBytes(p));}catch(...){return {};}}
static std::wstring HistoryField(const std::wstring& text,const std::wstring& prefix){std::wistringstream in(text);std::wstring line;while(std::getline(in,line)){if(!line.empty()&&line.back()==L'\r')line.pop_back();if(line.rfind(prefix,0)==0)return line.substr(prefix.size());}return {};}
static std::wstring HistoryPart(const std::wstring& text,const std::wstring& start,const std::wstring& end=L" | "){auto pos=text.find(start);if(pos==std::wstring::npos)return {};pos+=start.size();auto stop=text.find(end,pos);return text.substr(pos,stop==std::wstring::npos?stop:stop-pos);}
static CompileHistoryRow LoadCompileHistoryRow(const fs::path& dir){
 CompileHistoryRow r;r.dir=dir;auto settings=ReadHistoryText(dir/L"settings.txt"),summary=ReadHistoryText(dir/L"summary.txt");r.output=ReadLogFirstLine(dir/L"settings.txt");if(r.output.empty())r.output=HistoryField(summary,L"Requested output: ");
 r.session=ReadLogFirstLine(dir/L"session.txt");if(r.session.empty())r.session=HistoryField(settings,L"Session: ");if(r.session.empty())r.session=HistoryField(summary,L"Session: ");
 // Only explicit absolute .tce paths identify a named session. Never group by basename.
 if(!r.session.empty()){fs::path p(r.session);if(!p.is_absolute()||!SamePath(p.extension().wstring(),L".tce"))r.session.clear();}
 auto stamp=HistoryField(settings,L"Started local: ");if(stamp.size()!=15){auto name=dir.filename().wstring();auto pos=name.find(L"__");if(pos!=std::wstring::npos)stamp=name.substr(pos+2,15);}bool validStamp=stamp.size()==15&&stamp[8]==L'-';if(validStamp)for(size_t i=0;i<stamp.size();++i)if(i!=8&&(stamp[i]<L'0'||stamp[i]>L'9'))validStamp=false;
 r.cells[0]=validStamp?stamp.substr(0,4)+L"-"+stamp.substr(4,2)+L"-"+stamp.substr(6,2)+L" "+stamp.substr(9,2)+L":"+stamp.substr(11,2)+L":"+stamp.substr(13,2):L"";
 r.cells[1]=HistoryField(summary,L"Status: ");if(r.cells[1].empty())r.cells[1]=L"Unknown / incomplete";
 std::wistringstream in(settings);std::wstring line;std::getline(in,line);std::getline(in,line);if(!line.empty()&&line.back()==L'\r')line.pop_back();
 auto codec=line.substr(0,line.find(L" | "));r.cells[2]=codec==L"av1_nvenc"?L"AV1":codec==L"hevc_nvenc"?L"HEVC":codec==L"h264_nvenc"?L"H.264":L"";r.cells[3]=HistoryPart(line,L" | ",L" Mbps");r.cells[5]=HistoryPart(line,L" | workers ");auto decoder=HistoryField(settings,L"Decoder: ");r.cells[4]=decoder.rfind(L"CUDA",0)==0?L"CUDA":decoder==L"CPU"?L"CPU":L"";r.cells[6]=HistoryField(summary,L"Elapsed: ");r.cells[7]=HistoryField(summary,L"Output size: ");
 auto audio=HistoryField(settings,L"Audio channels: ");if(audio.empty())audio=L"Not recorded";auto preset=HistoryField(settings,L"NVENC preset: ");preset=preset.substr(0,preset.find(L" | "));auto fades=HistoryPart(line,L" | opening/closing/dates/audio ",L"\r");auto fadeMs=HistoryPart(line,L" | fade ms ");
 r.details=L"Session: "+(r.session.empty()?L"Unlinked / untitled":r.session)+L"\r\nLog: "+dir.filename().wstring()+L"\r\nOutput: "+(r.output.empty()?L"Unavailable":r.output)+L"\r\nCodec: "+r.cells[2]+L" | Bitrate: "+r.cells[3]+L" Mbps | Preset: "+preset+L" | Audio: "+audio+L"\r\nFades (opening/closing/dates/audio): "+fades+L" | Duration: "+fadeMs+L" ms\r\nRuntime: "+HistoryField(summary,L"Runtime: ")+L" | "+HistoryField(summary,L"Decode mode requested: ")+L"\r\n"+HistoryField(summary,L"Preflight: ");
 // Include the actual terminal report, including failure reasons and detailed timings.
 if(!summary.empty()){std::wstring readable;readable.reserve(summary.size());for(size_t i=0;i<summary.size();++i){if(summary[i]==L'\n'&&(i==0||summary[i-1]!=L'\r'))readable+=L'\r';readable+=summary[i];}r.details+=L"\r\n\r\n--- Recorded summary ---\r\n"+readable;}
 return r;
}
static double HistoryNumber(const std::wstring& s,int col){try{if(col==6){auto pos=s.find(L':');if(pos!=std::wstring::npos)return std::stod(s.substr(0,pos))*60+std::stod(s.substr(pos+1));}return std::stod(s);}catch(...){return -1;}}
// All history is discovered read-only from the existing CompileLogs directory.
// Named sessions are keyed by full recorded path; unidentified runs stay separate.
static void BuildHistoryGroups(CompileHistoryData& data){
 data.groups.clear();std::map<std::wstring,size_t,OrdinalLess> named;
 for(size_t i=0;i<data.rows.size();++i){auto& r=data.rows[i];size_t g=data.groups.size();
  if(!r.session.empty()){auto [it,inserted]=named.emplace(r.session,g);g=it->second;}
  if(g==data.groups.size()){CompileHistoryGroup item;item.session=r.session;data.groups.push_back(std::move(item));}
  data.groups[g].attempts.push_back(i);
 }
 for(auto& g:data.groups){
  std::sort(g.attempts.begin(),g.attempts.end(),[&](size_t a,size_t b){auto& x=data.rows[a];auto& y=data.rows[b];if(x.cells[0]!=y.cells[0])return x.cells[0]>y.cells[0];return x.dir.filename().wstring()>y.dir.filename().wstring();});
  const auto& latest=data.rows[g.attempts.front()];g.cells[0]=g.session.empty()?L"Unlinked: "+latest.dir.filename().wstring():Name(g.session);g.cells[1]=latest.cells[0];g.cells[2]=latest.cells[1];g.cells[3]=std::to_wstring(g.attempts.size());
  size_t successes=0,canceled=0,failed=0,unknown=0;const CompileHistoryRow* lastSuccess=nullptr;
  for(auto i:g.attempts){auto& r=data.rows[i];if(r.cells[1]==L"SUCCESS"){++successes;if(!lastSuccess)lastSuccess=&r;}else if(r.cells[1]==L"CANCELED")++canceled;else if(r.cells[1]==L"FAILED")++failed;else ++unknown;}
  g.cells[4]=lastSuccess?(lastSuccess->cells[0].empty()?L"Date unavailable":lastSuccess->cells[0]):L"";
  g.details=(g.session.empty()?L"Unlinked or untitled run: no reliable named session recorded.":L"Session: "+g.session)+L"\r\nAttempts: "+g.cells[3]+L" | Successful: "+std::to_wstring(successes)+L" | Canceled: "+std::to_wstring(canceled)+L" | Failed: "+std::to_wstring(failed)+L" | Other: "+std::to_wstring(unknown)+L"\r\nLatest recorded attempt: "+(g.cells[1].empty()?L"Date unavailable":g.cells[1])+L" | "+g.cells[2]+L"\r\nLast successful compilation: "+(lastSuccess?g.cells[4]+L" | "+lastSuccess->output:L"None recorded")+L"\r\nDouble-click this session or choose View attempts to inspect individual attempts.";
 }
}
static int CALLBACK CompareHistoryRows(LPARAM a,LPARAM b,LPARAM context){
 auto& d=*reinterpret_cast<CompileHistoryData*>(context);bool group=d.GroupView();int c=d.sortColumn;
 auto& x=group?d.groups[size_t(a)].cells[c]:d.rows[size_t(a)].cells[c];auto& y=group?d.groups[size_t(b)].cells[c]:d.rows[size_t(b)].cells[c];
 // Unknown values sort last in either direction.
 if(x.empty()!=y.empty())return x.empty()?1:-1;
 int cmp=0;if((group&&c==3)||(!group&&(c==3||c==5||c==6||c==7))){double m=HistoryNumber(x,c),n=HistoryNumber(y,c);cmp=m<n?-1:m>n?1:0;}else cmp=CompareStringOrdinal(x.c_str(),-1,y.c_str(),-1,TRUE)-CSTR_EQUAL;
 if(cmp)return d.descending?-cmp:cmp;
 auto& sx=group?d.groups[size_t(a)].cells[1]:d.rows[size_t(a)].cells[0];auto& sy=group?d.groups[size_t(b)].cells[1]:d.rows[size_t(b)].cells[0];
 if(sx!=sy)return sx>sy?-1:1;return a<b?-1:a>b?1:0;
}
static int SelectedHistoryIndex(HWND d,const CompileHistoryData& data){auto list=GetDlgItem(d,601);int i=ListView_GetNextItem(list,-1,LVNI_SELECTED);if(i<0)return -1;LVITEMW item{};item.mask=LVIF_PARAM;item.iItem=i;if(!SendMessageW(list,LVM_GETITEMW,0,reinterpret_cast<LPARAM>(&item))||item.lParam<0||size_t(item.lParam)>=(data.GroupView()?data.groups.size():data.rows.size()))return -1;return int(item.lParam);}
static CompileHistoryRow* SelectedHistoryRow(HWND d,CompileHistoryData& data){int i=SelectedHistoryIndex(d,data);return !data.GroupView()&&i>=0?&data.rows[size_t(i)]:nullptr;}
static bool HistoryOutputExists(const CompileHistoryRow* row){if(!row||row->cells[1]!=L"SUCCESS"||row->output.empty())return false;std::error_code ec;fs::path p(row->output);return p.is_absolute()&&SamePath(p.extension().wstring(),L".mp4")&&fs::is_regular_file(p,ec);}
static bool HistoryFolderExists(const CompileHistoryRow* row){if(!row||row->cells[1]!=L"SUCCESS"||row->output.empty())return false;std::error_code ec;fs::path p(row->output);return p.is_absolute()&&SamePath(p.extension().wstring(),L".mp4")&&fs::is_directory(p.parent_path(),ec);}
static void HistorySelection(HWND d,CompileHistoryData& data){
 int i=SelectedHistoryIndex(d,data);bool grouped=data.GroupView();auto r=SelectedHistoryRow(d,data);std::error_code ec;
 Text(GetDlgItem(d,604),grouped?(i>=0?data.groups[size_t(i)].details:L"Select a session to see its history."):(r?r->details:L"No compilation attempts for this session."));
 SendDlgItemMessageW(d,604,EM_SETSEL,0,0);SendDlgItemMessageW(d,604,EM_SCROLLCARET,0,0);
 EnableWindow(GetDlgItem(d,602),r&&fs::is_directory(r->dir,ec));EnableWindow(GetDlgItem(d,603),r&&fs::is_regular_file(r->dir/L"summary.txt",ec));EnableWindow(GetDlgItem(d,605),HistoryFolderExists(r));EnableWindow(GetDlgItem(d,606),HistoryOutputExists(r));
 Text(GetDlgItem(d,610),grouped?L"View attempts...":L"Back to all sessions");EnableWindow(GetDlgItem(d,610),grouped?i>=0:data.allScope&&data.group>=0);
}
static const wchar_t* HistoryColumnsKey(const CompileHistoryData& data){return data.GroupView()?L"CompileHistoryGroupColumns":L"CompileHistoryColumns";}
static void SaveHistoryColumns(HWND d,const CompileHistoryData& data){std::wstring cols;for(int i=0;i<(data.GroupView()?5:8);++i)cols+=std::to_wstring(ListView_GetColumnWidth(GetDlgItem(d,601),i))+L" ";SavePref(HistoryColumnsKey(data),cols);}
static void SaveHistoryLayout(HWND d,const CompileHistoryData& data){RECT r{};if(GetWindowRect(d,&r)&&!IsIconic(d)&&!IsZoomed(d))SavePref(L"CompileHistoryWindow",std::to_wstring(r.left)+L" "+std::to_wstring(r.top)+L" "+std::to_wstring(r.right-r.left)+L" "+std::to_wstring(r.bottom-r.top));SaveHistoryColumns(d,data);}
static void LayoutHistory(HWND d){
 RECT r{};GetClientRect(d,&r);RECT units{0,0,8,8};MapDialogRect(d,&units);int x=units.right,y=units.bottom;
 auto h=[&](int id){RECT q{};GetWindowRect(GetDlgItem(d,id),&q);return q.bottom-q.top;};auto w=[&](int id){RECT q{};GetWindowRect(GetDlgItem(d,id),&q);return q.right-q.left;};
 int buttons=r.bottom-y-h(602),detail=buttons-y-h(604),labelTop=y+h(608)+y/2,listTop=labelTop+h(607)+y/2;
 int left=x;for(int id:{608,609}){MoveWindow(GetDlgItem(d,id),left,y,w(id),h(id),TRUE);left+=w(id)+x;}
 MoveWindow(GetDlgItem(d,610),std::max<int>(left,int(r.right)-x-w(610)),y,w(610),h(610),TRUE);
 MoveWindow(GetDlgItem(d,607),x,labelTop,std::max(1,int(r.right)-2*x),h(607),TRUE);
 MoveWindow(GetDlgItem(d,601),x,listTop,std::max(1,int(r.right)-2*x),std::max(30,detail-y-listTop),TRUE);MoveWindow(GetDlgItem(d,604),x,detail,std::max(1,int(r.right)-2*x),h(604),TRUE);
 left=x;for(int id:{602,603,605,606}){int width=w(id);MoveWindow(GetDlgItem(d,id),left,buttons,width,h(id),TRUE);left+=width+x;}MoveWindow(GetDlgItem(d,IDCANCEL),r.right-x-w(IDCANCEL),buttons,w(IDCANCEL),h(IDCANCEL),TRUE);
}
static void PopulateCompileHistory(HWND d,CompileHistoryData& data,int restore=-1){
 data.ready=false;auto list=GetDlgItem(d,601);SendMessageW(list,WM_SETREDRAW,FALSE,0);ListView_DeleteAllItems(list);while(ListView_DeleteColumn(list,0)){}
 bool grouped=data.GroupView();const wchar_t* groupHeaders[]={L"Session",L"Last attempt",L"Latest status",L"Attempts",L"Last successful"};int groupWidths[]={174,108,88,55,108};const wchar_t* attemptHeaders[]={L"Started",L"Status",L"Codec",L"Mbps",L"Decode",L"Workers",L"Elapsed",L"Size"};int attemptWidths[]={108,72,45,42,48,47,65,76};
 int count=grouped?5:8;std::wistringstream saved(ReadPref(HistoryColumnsKey(data)));for(int i=0;i<count;++i){RECT q{0,0,grouped?groupWidths[i]:attemptWidths[i],0};MapDialogRect(d,&q);int width=q.right,prior=0;if(saved>>prior&&prior>=30&&prior<=2000)width=prior;LVCOLUMNW c{};c.mask=LVCF_TEXT|LVCF_WIDTH|LVCF_FMT;c.pszText=const_cast<wchar_t*>(grouped?groupHeaders[i]:attemptHeaders[i]);c.cx=width;c.fmt=(i==3||(!grouped&&i>=5))?LVCFMT_RIGHT:LVCFMT_LEFT;SendMessageW(list,LVM_INSERTCOLUMNW,i,reinterpret_cast<LPARAM>(&c));}
 data.visible.clear();if(grouped){for(size_t i=0;i<data.groups.size();++i)data.visible.push_back(i);data.sortColumn=data.globalSort;data.descending=data.globalDescending;}else{if(data.group>=0)data.visible=data.groups[size_t(data.group)].attempts;else for(size_t i=0;i<data.rows.size();++i)if(!data.rows[i].session.empty()&&SamePath(data.rows[i].session,data.currentSession))data.visible.push_back(i);data.sortColumn=data.attemptSort;data.descending=data.attemptDescending;}
 for(size_t i:data.visible){auto* cells=grouped?data.groups[i].cells:data.rows[i].cells;LVITEMW item{};item.mask=LVIF_TEXT|LVIF_PARAM;item.iItem=ListView_GetItemCount(list);item.pszText=cells[0].data();item.lParam=LPARAM(i);int index=int(SendMessageW(list,LVM_INSERTITEMW,0,reinterpret_cast<LPARAM>(&item)));if(index>=0)for(int col=1;col<count;++col){LVITEMW sub{};sub.iSubItem=col;sub.pszText=cells[col].data();SendMessageW(list,LVM_SETITEMTEXTW,index,reinterpret_cast<LPARAM>(&sub));}}
 ListView_SortItems(list,CompareHistoryRows,reinterpret_cast<LPARAM>(&data));int selected=0;if(restore>=0){LVFINDINFOW f{};f.flags=LVFI_PARAM;f.lParam=restore;int found=ListView_FindItem(list,-1,&f);if(found>=0)selected=found;}
 if(ListView_GetItemCount(list)>0){ListView_SetItemState(list,selected,LVIS_SELECTED|LVIS_FOCUSED,LVIS_SELECTED|LVIS_FOCUSED);ListView_EnsureVisible(list,selected,FALSE);}
 CheckRadioButton(d,608,609,data.allScope?609:608);EnableWindow(GetDlgItem(d,608),!data.currentSession.empty());
 std::wstring caption=grouped?L"All sessions: "+std::to_wstring(data.groups.size())+L" groups | "+std::to_wstring(data.rows.size())+L" attempts":L"Compilation attempts: "+(data.group>=0?data.groups[size_t(data.group)].cells[0]:Name(data.currentSession))+L" | "+std::to_wstring(data.visible.size())+L" attempts";
 if(data.skipped)caption+=L" | "+std::to_wstring(data.skipped)+L" unreadable log folder(s)";Text(GetDlgItem(d,607),caption);
 SendMessageW(list,WM_SETREDRAW,TRUE,0);InvalidateRect(list,nullptr,TRUE);data.ready=true;HistorySelection(d,data);
}
static void HistoryNavigate(HWND d,CompileHistoryData& data){
 if(data.GroupView()){int i=SelectedHistoryIndex(d,data);if(i<0)return;SaveHistoryColumns(d,data);data.returnGroup=i;data.group=i;PopulateCompileHistory(d,data);}
 else if(data.allScope&&data.group>=0){SaveHistoryColumns(d,data);data.group=-1;PopulateCompileHistory(d,data,data.returnGroup);}
}
static INT_PTR CALLBACK CompileHistoryProc(HWND d,UINT m,WPARAM w,LPARAM l){
 LRESULT value{};
 if(theme::ParentMessage(d,m,w,l,value))
  return m>=WM_CTLCOLORMSGBOX&&m<=WM_CTLCOLORSTATIC?value:TRUE;
 if(m==WM_SETTINGCHANGE||m==WM_SYSCOLORCHANGE){theme::ApplyWindow(d);return TRUE;}
 auto data=reinterpret_cast<CompileHistoryData*>(GetWindowLongPtrW(d,DWLP_USER));
 try{if(m==WM_INITDIALOG){data=reinterpret_cast<CompileHistoryData*>(l);SetWindowLongPtrW(d,DWLP_USER,reinterpret_cast<LONG_PTR>(data));
  CompileControl(d,L"BUTTON",L"Current session",BS_AUTORADIOBUTTON|WS_GROUP|WS_TABSTOP,608,8,8,95,16);CompileControl(d,L"BUTTON",L"All sessions",BS_AUTORADIOBUTTON|WS_TABSTOP,609,107,8,85,16);CompileControl(d,L"BUTTON",L"View attempts...",BS_PUSHBUTTON|WS_GROUP|WS_TABSTOP,610,468,8,130,17);
  CompileControl(d,L"STATIC",L"",SS_LEFT,607,8,29,590,14);
  auto list=CompileControl(d,WC_LISTVIEWW,L"",LVS_REPORT|LVS_SINGLESEL|LVS_SHOWSELALWAYS|WS_TABSTOP,601,8,47,590,125,WS_EX_CLIENTEDGE);ListView_SetExtendedListViewStyle(list,LVS_EX_FULLROWSELECT|LVS_EX_DOUBLEBUFFER|LVS_EX_GRIDLINES);
  CompileControl(d,L"EDIT",L"",ES_MULTILINE|ES_READONLY|ES_AUTOVSCROLL|WS_VSCROLL|WS_TABSTOP,604,8,180,590,76,WS_EX_CLIENTEDGE);
  CompileControl(d,L"BUTTON",L"Open log folder",BS_PUSHBUTTON|WS_TABSTOP,602,8,264,94,17);CompileControl(d,L"BUTTON",L"View summary",BS_PUSHBUTTON|WS_TABSTOP,603,106,264,85,17);CompileControl(d,L"BUTTON",L"Open output folder",BS_PUSHBUTTON|WS_TABSTOP,605,195,264,105,17);CompileControl(d,L"BUTTON",L"Play video",BS_PUSHBUTTON|WS_TABSTOP,606,304,264,75,17);CompileControl(d,L"BUTTON",L"Close",BS_DEFPUSHBUTTON|WS_TABSTOP,IDCANCEL,538,264,60,17);
  PopulateCompileHistory(d,*data);
  int x=0,y=0,width=0,height=0;std::wistringstream savedWindow(ReadPref(L"CompileHistoryWindow"));if(savedWindow>>x>>y>>width>>height&&x>=-100000&&x<=100000&&y>=-100000&&y<=100000&&width>=720&&width<=10000&&height>=400&&height<=10000){RECT r{x,y,x+width,y+height};auto mon=MonitorFromRect(&r,MONITOR_DEFAULTTONULL);MONITORINFO mi{};mi.cbSize=sizeof(mi);if(mon&&GetMonitorInfoW(mon,&mi)){width=std::min<int>(std::max(width,780),mi.rcWork.right-mi.rcWork.left);height=std::min<int>(std::max(height,460),mi.rcWork.bottom-mi.rcWork.top);x=std::clamp<int>(x,mi.rcWork.left,mi.rcWork.right-width);y=std::clamp<int>(y,mi.rcWork.top,mi.rcWork.bottom-height);SetWindowPos(d,nullptr,x,y,width,height,SWP_NOZORDER|SWP_NOACTIVATE);}}
  LayoutHistory(d);theme::ApplyWindow(d);if(auto tip=ListView_GetToolTips(list))theme::ApplyControl(tip);SetFocus(list);return FALSE;}
  if(m==WM_GETMINMAXINFO){auto* mm=reinterpret_cast<MINMAXINFO*>(l);RECT q{0,0,500,250};MapDialogRect(d,&q);mm->ptMinTrackSize.x=std::max<LONG>(q.right,780);mm->ptMinTrackSize.y=std::max<LONG>(q.bottom,460);return TRUE;}
  if(m==WM_SIZE&&data&&data->ready&&w!=SIZE_MINIMIZED){LayoutHistory(d);return TRUE;}
  if(m==WM_CLOSE){if(data&&data->ready)SaveHistoryLayout(d,*data);EndDialog(d,IDCANCEL);return TRUE;}
  if(m==WM_NOTIFY&&data&&data->ready){auto* hdr=reinterpret_cast<NMHDR*>(l);if(hdr->idFrom==601){if(hdr->code==LVN_COLUMNCLICK){int col=reinterpret_cast<NMLISTVIEW*>(l)->iSubItem;if(col>=0&&col<(data->GroupView()?5:8)){if(data->sortColumn==col)data->descending=!data->descending;else{data->sortColumn=col;data->descending=data->GroupView()?(col==1||col==3||col==4):col==0;}if(data->GroupView()){data->globalSort=data->sortColumn;data->globalDescending=data->descending;}else{data->attemptSort=data->sortColumn;data->attemptDescending=data->descending;}ListView_SortItems(GetDlgItem(d,601),CompareHistoryRows,reinterpret_cast<LPARAM>(data));HistorySelection(d,*data);}return TRUE;}if(hdr->code==LVN_ITEMCHANGED){HistorySelection(d,*data);return TRUE;}if(hdr->code==NM_DBLCLK||hdr->code==NM_RETURN){if(hdr->code==NM_DBLCLK&&reinterpret_cast<NMITEMACTIVATE*>(l)->iItem<0)return TRUE;if(data->GroupView())HistoryNavigate(d,*data);else SendMessageW(d,WM_COMMAND,602,0);return TRUE;}}}
  if(m!=WM_COMMAND||!data)return FALSE;int id=LOWORD(w);if(id==IDCANCEL){if(data->ready)SaveHistoryLayout(d,*data);EndDialog(d,IDCANCEL);return TRUE;}
  if(id==608||id==609){if(id==608&&data->currentSession.empty())return TRUE;bool all=id==609;SavePref(L"CompileHistoryScope",all?L"all":L"current");if(data->allScope!=all||data->group>=0){SaveHistoryColumns(d,*data);data->allScope=all;data->group=-1;PopulateCompileHistory(d,*data);}return TRUE;}
  if(id==610){HistoryNavigate(d,*data);return TRUE;}
  if(id==602||id==603||id==605||id==606){auto r=SelectedHistoryRow(d,*data);if(!r)return TRUE;fs::path p=r->dir;if(id==603)p/=L"summary.txt";if(id==605||id==606){if(id==606?!HistoryOutputExists(r):!HistoryFolderExists(r)){theme::Message(d,L"The recorded output file or folder is no longer available.",L"Compilation history",MB_OK|MB_ICONINFORMATION);return TRUE;}p=r->output;if(id==605)p=p.parent_path();}if(reinterpret_cast<INT_PTR>(ShellExecuteW(d,L"open",p.c_str(),nullptr,nullptr,SW_SHOWNORMAL))<=32)theme::Message(d,L"Could not open the requested file or folder.",L"Compilation history",MB_OK|MB_ICONWARNING);return TRUE;}
 }catch(...){theme::Message(d,L"Could not display compilation history.",L"Compilation history",MB_OK|MB_ICONWARNING);EndDialog(d,IDCANCEL);return TRUE;}return FALSE;
}
static void ShowSessionCompileHistory(){
 try{CompileHistoryData data;data.currentSession=sessionPath;data.allScope=sessionPath.empty()||ReadPref(L"CompileHistoryScope")==L"all";auto root=HistoryDir().parent_path()/L"CompileLogs";
  if(fs::exists(root))for(const auto& e:fs::directory_iterator(root)){try{std::error_code ec;if(!e.is_directory(ec)||e.is_symlink(ec))continue;auto dir=e.path();if(!fs::is_regular_file(dir/L"settings.txt",ec)&&!fs::is_regular_file(dir/L"summary.txt",ec))continue;data.rows.push_back(LoadCompileHistoryRow(dir));}catch(...){++data.skipped;}}
  BuildHistoryGroups(data);
  std::vector<WORD> t;auto dw=[&](DWORD n){t.push_back(WORD(n));t.push_back(WORD(n>>16));};auto str=[&](const wchar_t* v){while(*v)t.push_back(WORD(*v++));t.push_back(0);};dw(WS_POPUP|WS_CAPTION|WS_SYSMENU|WS_THICKFRAME|DS_MODALFRAME|DS_CENTER|DS_SETFONT);dw(0);t.push_back(0);t.push_back(0);t.push_back(0);t.push_back(640);t.push_back(306);t.push_back(0);t.push_back(0);str(L"Compilation history");t.push_back(9);str(L"Segoe UI");if(DialogBoxIndirectParamW(inst,reinterpret_cast<const DLGTEMPLATE*>(t.data()),mainWnd,CompileHistoryProc,reinterpret_cast<LPARAM>(&data))==-1)throw std::runtime_error("Cannot open history dialog");
 }catch(...){theme::Message(mainWnd,L"Could not read compilation history.",L"Compilation history",MB_OK|MB_ICONWARNING);}
}
static void CompileTick(){
 auto done=stagedCount.load();int phase=compilePhase.load();Ms elapsed=Ms(GetTickCount64()-renderStarted);std::wstring detail,result;{std::lock_guard<std::mutex> lock(renderMutex);detail=renderDetail;result=renderResult;}
 int progress=phase==0?(renderTotal?int(done*850/renderTotal):0):phase==1?850:phase==2?950:990;SendMessageW(renderBar,PBM_SETPOS,progress,0);std::wstring status=L"Compile "+std::to_wstring(done)+L" / "+std::to_wstring(renderTotal)+L" | Elapsed "+Time(elapsed)+L" | ";if(phase==0&&done>0&&done<renderTotal&&!Stopping())status+=L"Encode ETA ~"+Time(Ms(double(elapsed)*(renderTotal-done)/done))+L" | ";Status(status+(stopRender.load()&&!publishing.load()?L"Canceling...":detail));EnableWindow(cancelBtn,!publishing.load()&&!Stopping());
 if(!renderDone.load())return;if(renderThread.joinable())renderThread.join();{std::lock_guard<std::mutex> lock(renderMutex);result=renderResult;}bool success=publishedCount.load()==1&&!renderFailed.load();rendering=compiling=false;SendMessageW(renderBar,PBM_SETPOS,success?1000:0,0);lastCompileReport=result+L"\nElapsed: "+Time(elapsed);if(success){ApplyCompletedDurationCorrections();RecordSuccessfulCompile();}else completedDurationCorrections.clear();reviewTick=GetTickCount64();RefreshPlan();Enable();Status(success?L"Compilation complete. Originals untouched.":L"Compilation stopped. See report for staging and logs.");theme::Message(mainWnd,lastCompileReport.c_str(),success?L"Video compiled":L"Compilation stopped",MB_OK|(success?MB_ICONINFORMATION:MB_ICONWARNING));
}

static void BeginFinalize(){
 if(rendering||!ReadyToFinalize())return;
 try{
  RenderSpec s;s.dest=fs::canonical(output).wstring();s.ffmpeg=(fs::path(ffDir)/L"ffmpeg.exe").wstring();s.ffprobe=(fs::path(ffDir)/L"ffprobe.exe").wstring();s.gpu=SendMessageW(encoderBox,CB_GETCURSEL,0,0)!=1;int n=int(SendMessageW(workersBox,CB_GETCURSEL,0,0));s.workers=n==0?1:n==2?4:2;s.quality=QualityChoice();s.customRate=CustomRate();if(s.quality==CUSTOM_QUALITY&&!s.customRate)throw std::runtime_error("Enter a custom bitrate from 0.1 to 100 Mbps");
  if(!fs::is_directory(s.dest))throw std::runtime_error("Choose an existing output folder");
  for(size_t i=0;i<paths.size();++i){if(!EqualFinger(fingerprints[i],Finger(paths[i])))throw std::runtime_error("Source changed since selection. Reload the batch before rendering.");if(fs::equivalent(fs::path(paths[i]).parent_path(),s.dest))throw std::runtime_error("Choose a different output folder from the source folder");s.sources.push_back({paths[i],fingerprints[i]});if(plans[i].state==EditPlan::State::Excluded)++s.excluded;auto jobs=MakeJobs(paths[i],plans[i],fingerprints[i]);for(auto& j:jobs){if(fs::exists(fs::path(s.dest)/j.name)||std::any_of(s.jobs.begin(),s.jobs.end(),[&](auto& prior){return SamePath(prior.name,j.name);})){theme::Message(mainWnd,(L"Output name already exists or is duplicated in the batch:\n"+j.name+L"\nChoose a different destination or batch. Nothing was written.").c_str(),L"Output conflict",MB_OK|MB_ICONWARNING);return;}s.jobs.push_back(std::move(j));}}
  size_t copies=std::count_if(s.jobs.begin(),s.jobs.end(),[](auto& j){return j.copy;});auto confirm=L"Finalize "+std::to_wstring(paths.size())+L" reviewed recordings?\n\nOutput videos: "+std::to_wstring(s.jobs.size())+L"\nUnchanged copies: "+std::to_wstring(copies)+L"\nPrecise encodes: "+std::to_wstring(s.jobs.size()-copies)+L"\nExcluded: "+std::to_wstring(s.excluded)+L"\nEncoding bitrate: "+QualityName(s.quality,s.customRate)+L"\n\nDestination: "+s.dest+L"\n\nOriginals are not modified. Existing outputs are never overwritten.";
  if(theme::Message(mainWnd,confirm.c_str(),L"Finalize batch",MB_YESNO|MB_ICONQUESTION|MB_DEFBUTTON2)!=IDYES)return;
  if(vlc.player&&haveClip){ResetScrub();if(GetCapture()==timeline)ReleaseCapture();vlc.libvlc_media_player_set_pause(vlc.player,1);ApplyMute();}
  RecoveryTick(true);stopRender=false;renderFailed=false;renderDone=false;publishing=false;stagedCount=publishedCount=copiedCount=gpuCount=cpuCount=fallbackCount=0;{std::lock_guard<std::mutex> lock(renderMutex);renderDetail=L"Preparing finalization...";renderResult.clear();}renderTotal=s.jobs.size();renderStarted=GetTickCount64();rendering=true;SendMessageW(renderBar,PBM_SETRANGE32,0,1000);SendMessageW(renderBar,PBM_SETPOS,0,0);Enable();Status(L"Preparing finalization...");renderThread=std::thread(RenderBatch,std::move(s));
 }catch(const std::exception& e){rendering=false;Enable();std::string t=e.what();theme::Message(mainWnd,std::wstring(t.begin(),t.end()).c_str(),L"Finalization could not start",MB_OK|MB_ICONWARNING);}
}
static void CancelFinalize(){if(rendering&&!publishing.load()){stopRender=true;EnableWindow(cancelBtn,FALSE);Status(compiling?L"Canceling compilation; waiting for active operations to stop...":L"Canceling finalization; waiting for active operations to stop...");}}
static void RenderTick(){
 static ULONGLONG last=0;auto now=GetTickCount64();if(!rendering||(!renderDone.load()&&now-last<200))return;last=now;if(compiling){CompileTick();return;}size_t done=stagedCount.load(),pub=publishedCount.load();bool publish=publishing.load();Ms elapsed=Ms(GetTickCount64()-renderStarted);std::wstring detail,result;{std::lock_guard<std::mutex> lock(renderMutex);detail=renderDetail;result=renderResult;}
 if(stopRender.load()&&!publish&&detail!=L"Cleaning up canceled batch...")detail=L"Canceling...";
 int progress=renderTotal?int((done*900+pub*100)/renderTotal):0;SendMessageW(renderBar,PBM_SETPOS,progress,0);
 auto status=(publish?L"Publishing "+std::to_wstring(pub):L"Preparing "+std::to_wstring(done))+L" / "+std::to_wstring(renderTotal)+L" | Elapsed "+Time(elapsed)+L" | ";
 if(!publish&&done>0&&done<renderTotal&&!Stopping())status+=L"Stage ETA "+Time(Ms(double(elapsed)*(renderTotal-done)/done))+L" | ";
 Status(status+detail);EnableWindow(cancelBtn,!publish&&!Stopping());
 if(!renderDone.load())return;if(renderThread.joinable())renderThread.join();{std::lock_guard<std::mutex> lock(renderMutex);result=renderResult;}rendering=false;finalized=!renderFailed.load();SendMessageW(renderBar,PBM_SETPOS,finalized?1000:0,0);result+=L"\nElapsed: "+Time(elapsed);lastRenderReport=result;lastRenderMs=elapsed;lastOutputKnown=false;lastOutputBytes=0;if(finalized){RecordSuccessfulBatch();result=lastRenderReport;}reviewTick=GetTickCount64();MarkSessionDirty();RecoveryTick(true);RefreshPlan();Enable();Status(finalized?L"Finalization complete. Originals untouched.":L"Finalization stopped. See report for cleanup and log details.");theme::Message(mainWnd,result.c_str(),finalized?L"Batch finalized":L"Finalization stopped",MB_OK|(finalized?MB_ICONINFORMATION:MB_ICONWARNING));
}

static void ApplyEditorTheme(){
 theme::Caption(mainWnd);
 // Only visit direct controls. VLC owns the entire video subtree.
 for(HWND c=GetWindow(mainWnd,GW_CHILD);c;c=GetWindow(c,GW_HWNDNEXT)){
  if(c==video)continue;
  theme::ApplyControl(c);
  RedrawWindow(c,nullptr,nullptr,RDW_FRAME|RDW_INVALIDATE|RDW_ERASE|RDW_ALLCHILDREN);
 }
 if(tooltips){SendMessageW(tooltips,TTM_POP,0,0);theme::ApplyControl(tooltips);}
 editorMenus::Refresh(mainWnd,fileMenu,recentMenu);
 RedrawWindow(mainWnd,nullptr,nullptr,RDW_FRAME|RDW_INVALIDATE|RDW_ERASE|RDW_NOCHILDREN);
}
static LRESULT CALLBACK Proc(HWND h,UINT m,WPARAM w,LPARAM l){
 LRESULT value{};
 if(editorMenus::Handle(h,m,w,l,value))return value;
 if(!(m==WM_CTLCOLORSTATIC&&reinterpret_cast<HWND>(l)==video)&&theme::ParentMessage(h,m,w,l,value))return value;
 switch(m){
 case WM_SETTINGCHANGE:case WM_SYSCOLORCHANGE:if(GetMenu(h))ApplyEditorTheme();break;
 case WM_CREATE:{mainWnd=h;theme::requestedDark=ReadPref(L"DarkMode")==L"1";font=reinterpret_cast<HFONT>(GetStockObject(DEFAULT_GUI_FONT));filesBtn=Make(L"BUTTON",L"Select files...",BS_PUSHBUTTON|WS_TABSTOP,ID_FILES);outBtn=Make(L"BUTTON",L"Output folder...",BS_PUSHBUTTON|WS_TABSTOP,ID_OUT);vlcBtn=Make(L"BUTTON",L"VLC folder...",BS_PUSHBUTTON|WS_TABSTOP,ID_VLC);vlcStatus=Make(L"STATIC",L"VLC not initialized",SS_OWNERDRAW|SS_NOTIFY,ID_VLC_STATUS);sourceLabel=Make(L"STATIC",L"No recordings selected",SS_LEFTNOWORDWRAP);outLabel=Make(L"STATIC",L"No output folder selected",SS_PATHELLIPSIS);clipLabel=Make(L"STATIC",L"Select MP4 recordings",SS_PATHELLIPSIS);queueLabel=Make(L"STATIC",L"Batch queue",SS_LEFT);const wchar_t* orderLabels[]={L"Alphabetical",L"Chronological",L"Manual",L"Move up",L"Move down"};
 for(int i=0;i<5;++i)orderButtons[i]=Make(L"BUTTON",orderLabels[i],BS_OWNERDRAW|WS_TABSTOP,ID_ORDER_NAME+i);
 queueAddBtn=Make(L"BUTTON",L"+",BS_PUSHBUTTON,ID_QUEUE_ADD);queueRemoveBtn=Make(L"BUTTON",L"-",BS_PUSHBUTTON,ID_QUEUE_REMOVE);video=Make(L"STATIC",L"",SS_BLACKRECT|WS_CLIPCHILDREN|WS_CLIPSIBLINGS);queue=Make(L"LISTBOX",L"",LBS_NOTIFY|LBS_EXTENDEDSEL|LBS_NOINTEGRALHEIGHT|LBS_OWNERDRAWFIXED|LBS_HASSTRINGS|WS_VSCROLL|WS_TABSTOP,ID_QUEUE,WS_EX_CLIENTEDGE);if(!queue||!SetWindowSubclass(queue,QueueProc,42,0))return -1;timeline=Make(L"TCOEditorTimeline",L"",0,ID_TIMELINE);clockLabel=Make(L"STATIC",L"0:00.000 / 0:00.000",SS_LEFT);prevBtn=Make(L"BUTTON",L"<< Previous",BS_PUSHBUTTON,ID_PREV);backBtn=Make(L"BUTTON",L"-1 sec",BS_PUSHBUTTON,ID_BACK);playBtn=Make(L"BUTTON",L"Play",BS_PUSHBUTTON,ID_PLAY);fwdBtn=Make(L"BUTTON",L"+1 sec",BS_PUSHBUTTON,ID_FORWARD);nextBtn=Make(L"BUTTON",L"Next >>",BS_PUSHBUTTON,ID_NEXT);muteBtn=Make(L"BUTTON",L"Mute (M)",BS_PUSHBUTTON,ID_MUTE);statusLabel=Make(L"STATIC",L"Initializing playback...",SS_LEFTNOWORDWRAP);
 arriveBtn=Make(L"BUTTON",L"Arrival (A)",BS_PUSHBUTTON,ID_ARRIVE);departBtn=Make(L"BUTTON",L"Departure (D)",BS_PUSHBUTTON,ID_DEPART);gapStartBtn=Make(L"BUTTON",L"Gap start (I)",BS_PUSHBUTTON,ID_GAPSTART);gapEndBtn=Make(L"BUTTON",L"Gap end (O)",BS_PUSHBUTTON,ID_GAPEND);newGapBtn=Make(L"BUTTON",L"New gap (G)",BS_PUSHBUTTON,ID_NEWGAP);resetBtn=Make(L"BUTTON",L"Reset changes",BS_PUSHBUTTON,ID_RESET);
 bufferLabel=Make(L"STATIC",L"Buffer:",SS_LEFT);bufferBox=Make(L"COMBOBOX",L"",CBS_DROPDOWNLIST|WS_VSCROLL|WS_TABSTOP,ID_BUFFER);for(int i=0;i<=5;++i){auto t=std::to_wstring(i)+L" s";SendMessageW(bufferBox,CB_ADDSTRING,0,reinterpret_cast<LPARAM>(t.c_str()));}defaultGapBuffer=ParseGapBufferPreference(ReadPref(L"GapBufferSeconds"));SendMessageW(bufferBox,CB_SETCURSEL,int(defaultGapBuffer/1000),0);
 gapLabel=Make(L"STATIC",L"Edit gap:",SS_LEFT);gapBox=Make(L"COMBOBOX",L"",CBS_DROPDOWNLIST|WS_VSCROLL|WS_TABSTOP,ID_GAPSELECT);planLabel=Make(L"STATIC",L"No editing plan",SS_LEFTNOWORDWRAP);
 acceptBtn=Make(L"BUTTON",L"Accept & next (Enter)",BS_OWNERDRAW,ID_ACCEPT);excludeBtn=Make(L"BUTTON",L"Exclude & next (X)",BS_OWNERDRAW,ID_EXCLUDE);undoBtn=Make(L"BUTTON",L"Undo approval",BS_PUSHBUTTON,ID_UNDO);removeGapBtn=Make(L"BUTTON",L"Remove gap",BS_PUSHBUTTON,ID_REMOVEGAP);
 historyUndoBtn=Make(L"BUTTON",L"Undo",BS_OWNERDRAW|WS_TABSTOP,ID_EDIT_UNDO);
 historyRedoBtn=Make(L"BUTTON",L"Redo",BS_OWNERDRAW|WS_TABSTOP,ID_EDIT_REDO);
 ffBtn=Make(L"BUTTON",L"FFmpeg folder...",BS_PUSHBUTTON,ID_FFMPEG);ffStatus=Make(L"STATIC",L"FFmpeg not found",SS_OWNERDRAW|SS_NOTIFY,ID_FF_STATUS);finalizeBtn=Make(L"BUTTON",L"Finalize batch",BS_PUSHBUTTON,ID_FINALIZE);compileBtn=Make(L"BUTTON",L"Compile video...",BS_PUSHBUTTON,ID_COMPILE);cancelBtn=Make(L"BUTTON",L"Cancel render",BS_PUSHBUTTON,ID_CANCEL);encoderBox=Make(L"COMBOBOX",L"",CBS_DROPDOWNLIST|WS_VSCROLL|WS_TABSTOP,ID_ENCODER);for(auto t:{L"NVENC + CPU fallback",L"CPU only"})SendMessageW(encoderBox,CB_ADDSTRING,0,reinterpret_cast<LPARAM>(t));SendMessageW(encoderBox,CB_SETCURSEL,0,0);workersBox=Make(L"COMBOBOX",L"",CBS_DROPDOWNLIST|WS_VSCROLL|WS_TABSTOP,ID_WORKERS);for(auto t:{L"1 worker",L"2 workers",L"4 workers"})SendMessageW(workersBox,CB_ADDSTRING,0,reinterpret_cast<LPARAM>(t));SendMessageW(workersBox,CB_SETCURSEL,1,0);qualityBox=Make(L"COMBOBOX",L"",CBS_DROPDOWNLIST|WS_VSCROLL|WS_TABSTOP,ID_QUALITY);for(auto t:{L"Match source bitrate",L"Compact - 4 Mbps",L"Standard - 6 Mbps",L"High - 8 Mbps",L"Very high - 10 Mbps",L"Maximum - 12 Mbps",L"Custom bitrate"})SendMessageW(qualityBox,CB_ADDSTRING,0,reinterpret_cast<LPARAM>(t));int qi=0;try{qi=std::stoi(ReadPref(L"Quality"));}catch(...){}SendMessageW(qualityBox,CB_SETCURSEL,qi>=0&&qi<=CUSTOM_QUALITY?qi:0,0);auto savedCustom=ReadPref(L"CustomMbps");if(!ParseCustomMbps(savedCustom))savedCustom=L"6";customBox=Make(L"EDIT",L"",ES_AUTOHSCROLL|WS_TABSTOP,ID_CUSTOMRATE,WS_EX_CLIENTEDGE);SendMessageW(customBox,EM_SETLIMITTEXT,7,0);Text(customBox,savedCustom);customLabel=Make(L"STATIC",L"Mbps",SS_LEFT);renderBar=Make(PROGRESS_CLASSW,L"",PBS_SMOOTH);ffDir=DiscoverFFmpeg(ReadPref(L"FFmpegDir"));RefreshFF();sourceDir=ReadPref(L"SourceDir");if(sourceDir.empty())sourceDir=KnownFolder(FOLDERID_Videos);output=ReadPref(L"OutputDir");vlcDir=ReadPref(L"VlcDir");if(!output.empty())Text(outLabel,output);sessionNewBtn=Make(L"BUTTON",L"New session",BS_PUSHBUTTON,ID_SESSION_NEW);sessionOpenBtn=Make(L"BUTTON",L"Open session...",BS_PUSHBUTTON,ID_SESSION_OPEN);sessionSaveBtn=Make(L"BUTTON",L"Save session...",BS_PUSHBUTTON,ID_SESSION_SAVE);statsBtn=Make(L"BUTTON",L"Batch statistics...",BS_PUSHBUTTON,ID_STATS);openOutputBtn=Make(L"BUTTON",L"Open output",BS_PUSHBUTTON,ID_OPENOUTPUT);frameBackBtn=Make(L"BUTTON",L"< Frame",BS_PUSHBUTTON,ID_FRAMEBACK);frameForwardBtn=Make(L"BUTTON",L"Frame >",BS_PUSHBUTTON,ID_FRAMEFORWARD);statsLabel=Make(L"STATIC",L"",SS_LEFTNOWORDWRAP);
 HMENU menu=CreateMenu();fileMenu=CreatePopupMenu();AppendMenuW(fileMenu,MF_STRING,ID_SESSION_NEW,L"&New session\tCtrl+N");AppendMenuW(fileMenu,MF_STRING,ID_SESSION_OPEN,L"&Open session...\tCtrl+O");AppendMenuW(fileMenu,MF_STRING,ID_SESSION_SAVE,L"&Save session\tCtrl+S");AppendMenuW(fileMenu,MF_STRING,ID_SESSION_SAVEAS,L"Save session &as...\tCtrl+Shift+S");AppendMenuW(fileMenu,MF_STRING,ID_SESSION_REPORT,L"Last finalization report...");recentMenu=CreatePopupMenu();AppendMenuW(fileMenu,MF_POPUP,reinterpret_cast<UINT_PTR>(recentMenu),L"Recent sessions");AppendMenuW(fileMenu,MF_SEPARATOR,0,nullptr);AppendMenuW(fileMenu,MF_STRING,ID_SESSION_EXIT,L"E&xit");AppendMenuW(menu,MF_POPUP,reinterpret_cast<UINT_PTR>(fileMenu),L"&File");HMENU edit=CreatePopupMenu();
 AppendMenuW(edit,MF_STRING|MF_GRAYED,ID_EDIT_UNDO,L"&Undo\tCtrl+Z");
 AppendMenuW(edit,MF_STRING|MF_GRAYED,ID_EDIT_REDO,L"&Redo\tCtrl+Y");
 AppendMenuW(edit,MF_SEPARATOR,0,nullptr);
 AppendMenuW(edit,MF_STRING,editorMenus::Toggle,L"&Dark Mode");
 AppendMenuW(menu,MF_POPUP,reinterpret_cast<UINT_PTR>(edit),L"&Edit");
 HMENU reports=CreatePopupMenu();AppendMenuW(reports,MF_STRING,ID_STATS,L"Batch statistics...");AppendMenuW(reports,MF_STRING,ID_CSV,L"Export batch CSV...");AppendMenuW(reports,MF_STRING,ID_HISTORY,L"Open editing history folder...");AppendMenuW(reports,MF_STRING,ID_COMPILE_REPORT,L"Last compilation report...");AppendMenuW(reports,MF_STRING,ID_COMPILE_LOGS,L"Open compilation logs folder...");AppendMenuW(reports,MF_STRING,ID_COMPILE_HISTORY,L"Compilation history...");AppendMenuW(menu,MF_POPUP,reinterpret_cast<UINT_PTR>(reports),L"&Reports");HMENU help=CreatePopupMenu();AppendMenuW(help,MF_STRING,ID_KEYS,L"Keyboard shortcuts...");AppendMenuW(help,MF_STRING,ID_ABOUT,L"About TrailCam Editor...");AppendMenuW(menu,MF_POPUP,reinterpret_cast<UINT_PTR>(help),L"&Help");SetMenu(h,menu);LoadRecent();
 InitTips();RefreshPlan();Enable();ApplyEditorTheme();SetTimer(h,1,25,nullptr);PostMessageW(h,WM_APP+1,0,0);return 0;}
 case WM_APP+1:InitVlc(false);InitRecovery();if(!startupProject.empty()&&paths.empty())OpenSession(startupProject);else if(!startupProject.empty())Status(L"Recovered session takes precedence over startup project; open the requested project manually.");return 0;
 case WM_MEASUREITEM:{auto d=reinterpret_cast<MEASUREITEMSTRUCT*>(l);if(d&&d->CtlID==ID_QUEUE){d->itemHeight=19;return TRUE;}break;}
 case WM_DRAWITEM:{auto d=reinterpret_cast<const DRAWITEMSTRUCT*>(l);if(d&&(d->CtlID==ID_VLC_STATUS||d->CtlID==ID_FF_STATUS)){DrawVlcStatus(*d);return TRUE;}if(d&&d->CtlID>=ID_ORDER_NAME&&d->CtlID<=ID_ORDER_DOWN){DrawOrderButton(*d);return TRUE;}if(d&&d->CtlID==ID_QUEUE){DrawQueue(*d);return TRUE;}if(d&&(d->CtlID==ID_EDIT_UNDO||d->CtlID==ID_EDIT_REDO)){DrawHistoryButton(*d);return TRUE;}if(d&&(d->CtlID==ID_ACCEPT||d->CtlID==ID_EXCLUDE)){DrawReviewButton(*d);return TRUE;}break;}
 case WM_SIZE:if(w!=SIZE_MINIMIZED)Layout();return 0;
 case WM_EXITSIZEMOVE:RefreshLayoutPaint(true);return 0;
 case WM_GETMINMAXINFO:{auto p=reinterpret_cast<MINMAXINFO*>(l);p->ptMinTrackSize={1060,740};return 0;}
 case WM_TIMER:UpdateReviewTime();if(rendering)RenderTick();else {SampleTick();Tick();RecoveryTick();}return 0;
 case WM_COMMAND:
 if(!l&&LOWORD(w)==editorMenus::Toggle){
  theme::requestedDark=!theme::requestedDark;
  SavePref(L"DarkMode",theme::requestedDark?L"1":L"0");
  ApplyEditorTheme();return 0;
 }
 if(rendering){if(LOWORD(w)==ID_CANCEL)CancelFinalize();return 0;}if(LOWORD(w)>=ID_RECENT_FIRST&&LOWORD(w)<ID_RECENT_FIRST+recentPaths.size()){auto selected=recentPaths[LOWORD(w)-ID_RECENT_FIRST];OpenSession(selected);return 0;}switch(LOWORD(w)){
 case ID_ORDER_NAME:case ID_ORDER_DATE:case ID_ORDER_MANUAL:case ID_ORDER_UP:case ID_ORDER_DOWN:
  OrderQueue(LOWORD(w));SetFocus(queue);break;
 case ID_EDIT_UNDO:case ID_EDIT_REDO:ApplyHistory(LOWORD(w)==ID_EDIT_REDO);SetFocus(mainWnd);break;
 case ID_OPENOUTPUT:OpenOutputFolder();break;case ID_KEYS:ShowKeys();break;case ID_FRAMEBACK:StepFrame(-1);break;case ID_FRAMEFORWARD:StepFrame(1);break;case ID_STATS:ShowStats();break;case ID_CSV:ExportCsv();break;case ID_HISTORY:OpenHistoryFolder();break;case ID_ABOUT:ShowAbout();break;case ID_SESSION_NEW:NewSession();break;case ID_SESSION_OPEN:OpenSession();break;case ID_SESSION_SAVE:SaveSession(false);break;case ID_SESSION_SAVEAS:SaveSession(true);break;case ID_SESSION_REPORT:if(!lastRenderReport.empty())theme::Message(h,lastRenderReport.c_str(),L"Last finalization report (historical)",MB_OK|MB_ICONINFORMATION);break;case ID_SESSION_EXIT:SendMessageW(h,WM_CLOSE,0,0);break;case ID_FFMPEG:ChooseFFmpeg();break;case ID_COMPILE:BeginCompile();break;case ID_COMPILE_REPORT:if(lastCompileReport.empty())theme::Message(h,L"No compilation attempted in this application run. Previous logs are available in Reports.",L"Compilation report",MB_OK|MB_ICONINFORMATION);else theme::Message(h,lastCompileReport.c_str(),L"Last compilation report (historical)",MB_OK|MB_ICONINFORMATION);break;case ID_COMPILE_LOGS:OpenCompileLogs();break;case ID_COMPILE_HISTORY:ShowSessionCompileHistory();break;case ID_FINALIZE:BeginFinalize();break;case ID_QUALITY:if(HIWORD(w)==CBN_SELCHANGE){SavePref(L"Quality",std::to_wstring(QualityChoice()));finalized=false;MarkSessionDirty();RefreshSampleLabel();Enable();}else if(HIWORD(w)==CBN_CLOSEUP)SetFocus(mainWnd);break;case ID_CUSTOMRATE:if(HIWORD(w)==EN_CHANGE&&customBox&&!loadingSession){if(QualityChoice()==CUSTOM_QUALITY)finalized=false;MarkSessionDirty();if(CustomRate()>0){wchar_t b[32]{};GetWindowTextW(customBox,b,int(std::size(b)));SavePref(L"CustomMbps",b);}RefreshSampleLabel();if(finalizeBtn)EnableWindow(finalizeBtn,ReadyToFinalize());}break;case ID_ENCODER:case ID_WORKERS:if(HIWORD(w)==CBN_SELCHANGE){finalized=false;MarkSessionDirty();Enable();}else if(HIWORD(w)==CBN_CLOSEUP)SetFocus(mainWnd);break;case ID_QUEUE_ADD:AddQueueFiles();break;case ID_QUEUE_REMOVE:RemoveQueueFile();break;case ID_FILES:SelectFiles();break;case ID_OUT:{auto v=Pick(true,output.empty()?KnownFolder(FOLDERID_Videos):output,L"Choose output folder");if(!v.empty()){if(!SamePath(output,v.front())){finalized=false;MarkSessionDirty();}output=v.front();Text(outLabel,output);SavePref(L"OutputDir",output);Enable();}break;}case ID_VLC:ChooseVlcFolder();break;case ID_QUEUE:
 if(HIWORD(w)==LBN_SELCHANGE)
  QueueSelectionChanged(!queueGesture&&GetCapture()!=queue&&!(GetKeyState(VK_CONTROL)&0x8000)&&!(GetKeyState(VK_SHIFT)&0x8000));
 break;case ID_PREV:LoadClip(current-1);break;case ID_NEXT:LoadClip(current+1);break;case ID_PLAY:TogglePlay();break;case ID_BACK:Seek(position-1000,true);break;case ID_FORWARD:Seek(position+1000,true);break;case ID_ARRIVE:case ID_DEPART:case ID_GAPSTART:case ID_GAPEND:case ID_NEWGAP:case ID_REMOVEGAP:case ID_RESET:case ID_ACCEPT:case ID_EXCLUDE:case ID_UNDO:EditCommand(LOWORD(w));break;case ID_BUFFER:case ID_GAPSELECT:if(HIWORD(w)==CBN_SELCHANGE)EditCommand(LOWORD(w));else if(HIWORD(w)==CBN_CLOSEUP)SetFocus(mainWnd);break;case ID_MUTE:if(IsWindowEnabled(muteBtn)){muted=!muted;MarkSessionDirty();ApplyMute();Text(muteBtn,muted?L"Unmute (M)":L"Mute (M)");}break;}return 0;
 case WM_CLOSE:if(rendering){if(!publishing.load()&&theme::Message(h,L"Cancel the active render? Close again when it stops.",compiling?L"Compilation in progress":L"Finalization in progress",MB_YESNO|MB_ICONQUESTION|MB_DEFBUTTON2)==IDYES)CancelFinalize();return 0;}if(!ConfirmDiscard())return 0;SaveWindowPlacement();ClearRecovery();if(recoveryLock){CloseHandle(recoveryLock);recoveryLock=nullptr;}StopSample();KillTimer(h,1);if(tooltips){DestroyWindow(tooltips);tooltips=nullptr;}vlc.Close();DestroyWindow(h);return 0;case WM_DESTROY:StopSample();KillTimer(h,1);vlc.Close();PostQuitMessage(0);return 0;}return DefWindowProcW(h,m,w,l);}
int APIENTRY wWinMain(HINSTANCE h,HINSTANCE,LPWSTR,int show){inst=h;int argc=0;auto argv=CommandLineToArgvW(GetCommandLineW(),&argc);if(argv){if(argc==2){try{startupProject=fs::absolute(argv[1]).wstring();}catch(...){startupProject=argv[1];}}LocalFree(argv);}SetProcessDPIAware();HRESULT hr=CoInitializeEx(nullptr,COINIT_APARTMENTTHREADED|COINIT_DISABLE_OLE1DDE);if(FAILED(hr))return 1;INITCOMMONCONTROLSEX ic{sizeof(ic),ICC_STANDARD_CLASSES|ICC_WIN95_CLASSES};InitCommonControlsEx(&ic);WNDCLASSW wc{};wc.hInstance=h;wc.hCursor=LoadCursorW(nullptr,IDC_ARROW);wc.hbrBackground=GetSysColorBrush(COLOR_WINDOW);wc.lpfnWndProc=TimelineProc;wc.lpszClassName=L"TCOEditorTimeline";RegisterClassW(&wc);wc.lpfnWndProc=Proc;wc.lpszClassName=L"TCOEditorMain";wc.hbrBackground=GetSysColorBrush(COLOR_BTNFACE);wc.hIcon=LoadIconW(h,MAKEINTRESOURCEW(107));if(!wc.hIcon)wc.hIcon=LoadIconW(nullptr,IDI_APPLICATION);RegisterClassW(&wc);HWND window=CreateWindowExW(0,wc.lpszClassName,L"TrailCam Editor 1.0.6.0 - Untitled session",WS_OVERLAPPEDWINDOW|WS_CLIPCHILDREN,CW_USEDEFAULT,CW_USEDEFAULT,1300,850,nullptr,nullptr,h,nullptr);if(!window){CoUninitialize();return 1;}bool savedMax=RestoreWindowPlacement(window);ShowWindow(window,savedMax?SW_SHOWMAXIMIZED:show);UpdateWindow(window);MSG msg{};while(GetMessageW(&msg,nullptr,0,0)>0){RelayTipMessage(msg);if(!rendering&&msg.message==WM_KEYDOWN&&GetAncestor(msg.hwnd,GA_ROOT)==window&&!(msg.lParam&(1LL<<30))){bool ctrl=(GetKeyState(VK_CONTROL)&0x8000)!=0;bool handled=true;if(ctrl){
 if(msg.hwnd!=customBox&&(msg.wParam=='Z'||msg.wParam=='Y')&&!(GetKeyState(VK_MENU)&0x8000)){
  ApplyHistory(msg.wParam=='Y'||(GetKeyState(VK_SHIFT)&0x8000));continue;
 }
 int command=msg.wParam=='N'?ID_SESSION_NEW:msg.wParam=='O'?ID_SESSION_OPEN:msg.wParam=='S'?((GetKeyState(VK_SHIFT)&0x8000)?ID_SESSION_SAVEAS:ID_SESSION_SAVE):0;if(command){SendMessageW(window,WM_COMMAND,command,0);continue;}}if(msg.hwnd==bufferBox||msg.hwnd==gapBox||msg.hwnd==encoderBox||msg.hwnd==workersBox||msg.hwnd==qualityBox||msg.hwnd==customBox){TranslateMessage(&msg);DispatchMessageW(&msg);continue;}switch(msg.wParam){case VK_RETURN:if(!ctrl)EditCommand(ID_ACCEPT);else handled=false;break;case 'A':if(!ctrl)EditCommand(ID_ARRIVE);else handled=false;break;case 'D':if(!ctrl)EditCommand(ID_DEPART);else handled=false;break;case 'I':if(!ctrl)EditCommand(ID_GAPSTART);else handled=false;break;case 'O':if(!ctrl)EditCommand(ID_GAPEND);else handled=false;break;case 'G':if(!ctrl)EditCommand(ID_NEWGAP);else handled=false;break;case 'R':if(!ctrl)EditCommand(ID_RESET);else handled=false;break;case 'X':if(!ctrl)EditCommand(ID_EXCLUDE);else handled=false;break;case 'M':if(!ctrl)SendMessageW(window,WM_COMMAND,MAKEWPARAM(ID_MUTE,BN_CLICKED),reinterpret_cast<LPARAM>(muteBtn));else handled=false;break;case VK_OEM_COMMA:if(!ctrl)StepFrame(-1);else handled=false;break;case VK_OEM_PERIOD:if(!ctrl)StepFrame(1);else handled=false;break;case VK_SPACE:TogglePlay();break;case VK_LEFT:if(ctrl)LoadClip(current-1);else Seek(position-1000,true);break;case VK_RIGHT:if(ctrl)LoadClip(current+1);else Seek(position+1000,true);break;default:handled=false;}if(handled)continue;}TranslateMessage(&msg);DispatchMessageW(&msg);}CoUninitialize();return int(msg.wParam);}
