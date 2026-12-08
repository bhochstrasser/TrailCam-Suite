#include "framework.h"
#include <commctrl.h>
#include <commdlg.h>
#include <shobjidl.h>
#include <shlobj.h>
#include <memory>
#include <thread>
#include <chrono>
#include <algorithm>
#include <string>
#include <exception>
#include <fstream>
#include <shellapi.h>
#include <vector>
#include <atomic>
#include <cwctype>
#include <system_error>
#include <cwchar>
#include <stdexcept>
#include <cstdlib>
#include "BatchScanner.h"
#pragma comment(lib,"Comctl32.lib")
#pragma comment(lib,"Comdlg32.lib")
#pragma comment(lib,"Ole32.lib")
#pragma comment(lib,"Shell32.lib")
namespace {
using namespace trailcam;
HWND win, source, browse, recursive, workers, scan, cancel, save, list, progress, status, sourceLabel, workersLabel;
HFONT font;
HWND destination, destBrowse, destLabel, mode, process, modeLabel, autoScroll, openDest, openLog, about, settingsButton, profileLabel, profileCombo, sourceSubfolder;
int sortColumn=0; bool ascending=true;
std::vector<size_t> viewOrder;
std::vector<ScanRow> displayed;
std::vector<std::wstring> operationStatus;
std::atomic<size_t> opDone{0};
std::atomic<bool> opFinished{false}, opCancel{false};
bool operating=false, applied=false;
std::wstring opSummary, logPath;
std::filesystem::path settings;
std::unique_ptr<ScanState> state;
std::thread job;
std::chrono::steady_clock::time_point started;
bool busy=false, closing=false;
enum { BROWSE=101, SCAN, CANCEL, SAVE, DEST, MODE, PROCESS, SOURCEEDIT, AUTOSCROLL, OPENDEST, OPENLOG, ABOUT, RECURSIVE, SETTINGSBTN, MAINPROFILE, SOURCESUBFOLDER };
HWND control(const wchar_t* cls,const wchar_t* text,DWORD style,int id=0,DWORD ex=0){
    HWND h=CreateWindowExW(ex,cls,text,WS_CHILD|WS_VISIBLE|style,0,0,0,0,win,reinterpret_cast<HMENU>(static_cast<INT_PTR>(id)),GetModuleHandleW(nullptr),nullptr);
    SendMessageW(h,WM_SETFONT,reinterpret_cast<WPARAM>(font),TRUE); return h;
}
void layout(){ RECT r{}; GetClientRect(win,&r); int w=r.right,h=r.bottom;
    HDWP d=BeginDeferWindowPos(28);
    auto pos=[&](HWND c,int x,int y,int cx,int cy){if(d)d=DeferWindowPos(d,c,nullptr,x,y,(std::max)(1,cx),(std::max)(1,cy),SWP_NOZORDER|SWP_NOACTIVATE);};
    pos(sourceLabel,12,15,90,24); pos(source,105,12,w-220,28); pos(browse,w-104,12,92,28);
    pos(destLabel,12,51,90,24); pos(destination,105,48,w-220,28); pos(destBrowse,w-104,48,92,28);
    pos(recursive,12,86,175,26); pos(workersLabel,200,89,100,24); pos(workers,300,85,75,160);
    pos(scan,395,84,100,30); pos(cancel,505,84,90,30); pos(save,605,84,110,30);
    pos(modeLabel,12,125,90,24); pos(mode,105,121,250,120); pos(process,395,120,180,30); pos(autoScroll,605,122,150,26);
    pos(openDest,12,156,180,28); pos(openLog,202,156,180,28); pos(about,395,156,100,28); pos(settingsButton,505,156,100,28);
    pos(sourceSubfolder,12,226,w-24,26); pos(profileLabel,12,194,90,24); pos(profileCombo,105,190,w-120,220);
    pos(list,12,260,w-24,h-325); pos(progress,12,h-55,w-24,18); pos(status,12,h-31,w-24,24);
    if(d)EndDeferWindowPos(d);
}
bool renameMode(){return SendMessageW(mode,CB_GETCURSEL,0,0)==1;}
void enable(){ for(HWND h:{source,browse,recursive,workers,scan,mode,profileCombo}) EnableWindow(h,!busy); EnableWindow(destination,!busy&&!renameMode()); EnableWindow(destBrowse,!busy&&!renameMode()); EnableWindow(sourceSubfolder,!busy&&!renameMode()); EnableWindow(cancel,busy); EnableWindow(openDest,!busy); EnableWindow(settingsButton,!busy); EnableWindow(openLog,!busy&&!logPath.empty()); EnableWindow(save,!busy&&state&&!state->rows.empty()); EnableWindow(process,!busy&&!applied&&state&&state->done&&!state->cancelled&&state->error.empty()&&!state->rows.empty()); }
void error(const std::wstring& s){MessageBoxW(win,s.c_str(),L"TrailCam Organizer",MB_OK|MB_ICONERROR);}
std::wstring getText(HWND h){int n=GetWindowTextLengthW(h);std::wstring s(n+1,L'\0');GetWindowTextW(h,s.data(),n+1);s.resize(n);return s;}
// Resolve one destination per selected source folder, not per nested ZIP folder.
std::filesystem::path effectiveDestination(){
    namespace fs=std::filesystem;
    fs::path base=getText(destination);
    if(base.empty()||SendMessageW(sourceSubfolder,BM_GETCHECK,0,0)!=BST_CHECKED)return base;
    fs::path selected=fs::path(getText(source)).lexically_normal();
    while(!selected.empty()&&!selected.has_filename()&&selected!=selected.root_path())selected=selected.parent_path();
    auto name=selected.filename();
    if(name.empty()||name==L"."||name==L"..")return {};
    return base/name;
}
bool isWithin(const std::filesystem::path& child,const std::filesystem::path& parent){
    auto c=child.begin(),p=parent.begin();
    for(;p!=parent.end();++p,++c){if(c==child.end()||_wcsicmp(c->c_str(),p->c_str())!=0)return false;}
    return true;
}
// Prefer the current field, not the shell's most recently used folder.
void setDialogFolder(IFileDialog* dlg,std::filesystem::path p){
    while(!p.empty()&&p.is_absolute()){
        std::error_code ec;
        if(std::filesystem::is_directory(p,ec)){
            IShellItem* item=nullptr;
            if(SUCCEEDED(SHCreateItemFromParsingName(p.c_str(),nullptr,IID_PPV_ARGS(&item)))){
                HRESULT hr=dlg->SetFolder(item);
                item->Release();
                if(SUCCEEDED(hr))return;
            }
        }
        auto parent=p.parent_path();
        if(parent==p)break;
        p=parent;
    }
    // No accessible folder: use the shell's normal fallback.
}
void choose(HWND target){ IFileOpenDialog* dlg=nullptr; if(FAILED(CoCreateInstance(CLSID_FileOpenDialog,nullptr,CLSCTX_INPROC_SERVER,IID_PPV_ARGS(&dlg)))){error(L"Cannot open folder picker.");return;}
    DWORD flags=0; dlg->GetOptions(&flags); dlg->SetOptions(flags|FOS_PICKFOLDERS|FOS_FORCEFILESYSTEM|FOS_PATHMUSTEXIST);
    dlg->SetTitle(target==source?L"Select source folder":L"Select destination folder");
    setDialogFolder(dlg,getText(target));
    if(SUCCEEDED(dlg->Show(win))){IShellItem* item=nullptr; if(SUCCEEDED(dlg->GetResult(&item))){PWSTR path=nullptr; if(SUCCEEDED(item->GetDisplayName(SIGDN_FILESYSPATH,&path))){SetWindowTextW(target,path);CoTaskMemFree(path);}item->Release();}}dlg->Release();
}
#include "SettingsDialog.h"
configui::Profiles cameraProfiles;
std::wstring activeProfile=L"Misstech 1080p";
// Encode UTF-16 code units so even an older ANSI INI preserves Unicode names.
std::wstring encodeProfileName(const std::wstring& n){std::wstring out;for(wchar_t ch:n){wchar_t b[5]{};swprintf_s(b,L"%04X",static_cast<unsigned>(ch));out+=b;}return out;}
std::wstring decodeProfileName(const std::wstring& n){if(n.empty()||n.size()%4||n.size()>320)return {};std::wstring out;try{for(size_t i=0;i<n.size();i+=4){size_t used=0;auto v=std::stoul(n.substr(i,4),&used,16);if(used!=4||!v)return {};out+=static_cast<wchar_t>(v);}}catch(...){return {};}return out;}
bool saveProfiles(const configui::Profiles& profiles,const std::wstring& active){if(settings.empty())return false;std::wstring data;auto add=[&](const std::wstring& key,const std::wstring& val){data+=key+L"="+val;data.push_back(L'\0');};add(L"Count",std::to_wstring(profiles.size()));add(L"Active",encodeProfileName(active));for(size_t i=0;i<profiles.size();++i){auto k=std::to_wstring(i);auto& c=profiles[i].crop;add(L"Name"+k,encodeProfileName(profiles[i].name));add(L"Crop"+k,std::to_wstring(c.x)+L","+std::to_wstring(c.y)+L","+std::to_wstring(c.width)+L","+std::to_wstring(c.height)+L","+std::to_wstring(c.threshold));}data.push_back(L'\0');return WritePrivateProfileSectionW(L"CameraProfiles",data.c_str(),settings.c_str())!=FALSE;}
void loadProfiles(){auto c=GetOcrConfig();cameraProfiles.clear();if(!settings.empty()){auto path=settings.c_str();wchar_t b[512]{};auto count=(std::min)(50u,GetPrivateProfileIntW(L"CameraProfiles",L"Count",0,path));for(unsigned i=0;i<count;++i){auto k=std::to_wstring(i);GetPrivateProfileStringW(L"CameraProfiles",(L"Name"+k).c_str(),L"",b,512,path);auto name=decodeProfileName(b);if(name.empty())continue;GetPrivateProfileStringW(L"CameraProfiles",(L"Crop"+k).c_str(),L"",b,512,path);auto v=c;if(swscanf_s(b,L"%d,%d,%d,%d,%d",&v.x,&v.y,&v.width,&v.height,&v.threshold)!=5||v.x<0||v.y<0||v.width<2||v.height<2||v.x>100000||v.y>100000||v.width>100000||v.height>100000||v.threshold<0||v.threshold>255)continue;cameraProfiles.push_back({name,v});}GetPrivateProfileStringW(L"CameraProfiles",L"Active",L"",b,512,path);auto n=decodeProfileName(b);if(!n.empty())activeProfile=n;}
if(cameraProfiles.empty()){activeProfile=L"Misstech 1080p";cameraProfiles.push_back({activeProfile,c});}auto it=std::find_if(cameraProfiles.begin(),cameraProfiles.end(),[](const configui::CameraProfile& p){return p.name==activeProfile;});if(it==cameraProfiles.end())it=cameraProfiles.begin();activeProfile=it->name;auto v=it->crop;v.ffmpeg=c.ffmpeg;v.tesseract=c.tesseract;SetOcrConfig(v);}
void showProfile(){
    SetWindowTextW(win,(L"TrailCam Organizer - 1.0.0.0 | "+activeProfile).c_str());
    SendMessageW(profileCombo,CB_RESETCONTENT,0,0);
    for(size_t i=0;i<cameraProfiles.size();++i){
        auto index=SendMessageW(profileCombo,CB_ADDSTRING,0,reinterpret_cast<LPARAM>(cameraProfiles[i].name.c_str()));
        if(index>=0){SendMessageW(profileCombo,CB_SETITEMDATA,index,i);if(cameraProfiles[i].name==activeProfile)SendMessageW(profileCombo,CB_SETCURSEL,index,0);}
    }
}
void invalidateScan(){state.reset();displayed.clear();viewOrder.clear();operationStatus.clear();applied=true;ListView_DeleteAllItems(list);SendMessageW(progress,PBM_SETPOS,0,0);enable();SetWindowTextW(status,L"Profile/settings changed. Scan again before processing.");}
void selectMainProfile(){
    auto idx=SendMessageW(profileCombo,CB_GETCURSEL,0,0);if(idx==CB_ERR)return;
    auto i=static_cast<size_t>(SendMessageW(profileCombo,CB_GETITEMDATA,idx,0));if(i>=cameraProfiles.size())return;
    const auto& p=cameraProfiles[i];if(p.name==activeProfile)return;
    if(!saveProfiles(cameraProfiles,p.name)){showProfile();error(L"Could not save active profile.");return;}
    auto c=GetOcrConfig();auto v=p.crop;v.ffmpeg=c.ffmpeg;v.tesseract=c.tesseract;SetOcrConfig(v);activeProfile=p.name;showProfile();invalidateScan();
}


void saveOcr(){if(settings.empty())return;auto c=GetOcrConfig();auto p=settings.c_str();WritePrivateProfileStringW(L"OCR",L"FFmpeg",c.ffmpeg.c_str(),p);WritePrivateProfileStringW(L"OCR",L"Tesseract",c.tesseract.c_str(),p);const wchar_t* keys[]={L"X",L"Y",L"Width",L"Height",L"Threshold"};int vals[]={c.x,c.y,c.width,c.height,c.threshold};for(int i=0;i<5;++i)WritePrivateProfileStringW(L"OCR",keys[i],std::to_wstring(vals[i]).c_str(),p);}
void loadOcr(){if(settings.empty())return;auto c=GetOcrConfig();auto p=settings.c_str();wchar_t b[32768]{};GetPrivateProfileStringW(L"OCR",L"FFmpeg",c.ffmpeg.c_str(),b,32768,p);c.ffmpeg=b;GetPrivateProfileStringW(L"OCR",L"Tesseract",c.tesseract.c_str(),b,32768,p);c.tesseract=b;const wchar_t* keys[]={L"X",L"Y",L"Width",L"Height",L"Threshold"};int* vals[]={&c.x,&c.y,&c.width,&c.height,&c.threshold};for(int i=0;i<5;++i)*vals[i]=static_cast<int>(GetPrivateProfileIntW(L"OCR",keys[i],*vals[i],p));SetOcrConfig(c);}
void saveSettings(){if(settings.empty())return; auto path=settings.c_str(); WritePrivateProfileStringW(L"Folders",L"Source",getText(source).c_str(),path); WritePrivateProfileStringW(L"Folders",L"Destination",getText(destination).c_str(),path); WritePrivateProfileStringW(L"Scan",L"Workers",std::to_wstring(SendMessageW(workers,CB_GETCURSEL,0,0)).c_str(),path); WritePrivateProfileStringW(L"Scan",L"Recursive",SendMessageW(recursive,BM_GETCHECK,0,0)==BST_CHECKED?L"1":L"0",path); WritePrivateProfileStringW(L"Folders",L"SourceSubfolder",SendMessageW(sourceSubfolder,BM_GETCHECK,0,0)==BST_CHECKED?L"1":L"0",path); WritePrivateProfileStringW(L"Scan",L"AutoScroll",SendMessageW(autoScroll,BM_GETCHECK,0,0)==BST_CHECKED?L"1":L"0",path);
    WINDOWPLACEMENT p{sizeof(p)}; if(GetWindowPlacement(win,&p)){auto r=p.rcNormalPosition; const wchar_t* keys[]={L"Left",L"Top",L"Width",L"Height"}; int values[]={r.left,r.top,r.right-r.left,r.bottom-r.top}; for(int i=0;i<4;++i)WritePrivateProfileStringW(L"Window",keys[i],std::to_wstring(values[i]).c_str(),path); WritePrivateProfileStringW(L"Window",L"Maximized",p.showCmd==SW_SHOWMAXIMIZED?L"1":L"0",path);}
    for(int i=0;i<5;++i)WritePrivateProfileStringW(L"Columns",std::to_wstring(i).c_str(),std::to_wstring(ListView_GetColumnWidth(list,i)).c_str(),path);
}
void loadSettings(){ wchar_t dir[32768]{}; DWORD n=GetEnvironmentVariableW(L"LOCALAPPDATA",dir,32768); if(!n||n>=32768)return; std::error_code ec; settings=std::filesystem::path(dir)/L"TrailCamOrganizer"; std::filesystem::create_directories(settings,ec); if(ec){settings.clear();return;} settings/=L"settings.ini"; wchar_t b[32768]{}; auto path=settings.c_str(); GetPrivateProfileStringW(L"Folders",L"Source",getText(source).c_str(),b,32768,path);SetWindowTextW(source,b); GetPrivateProfileStringW(L"Folders",L"Destination",L"",b,32768,path);SetWindowTextW(destination,b); auto i=GetPrivateProfileIntW(L"Scan",L"Workers",2,path);SendMessageW(workers,CB_SETCURSEL,i<4?i:2,0);SendMessageW(recursive,BM_SETCHECK,GetPrivateProfileIntW(L"Scan",L"Recursive",1,path)?BST_CHECKED:BST_UNCHECKED,0); SendMessageW(sourceSubfolder,BM_SETCHECK,GetPrivateProfileIntW(L"Folders",L"SourceSubfolder",1,path)?BST_CHECKED:BST_UNCHECKED,0); SendMessageW(autoScroll,BM_SETCHECK,GetPrivateProfileIntW(L"Scan",L"AutoScroll",1,path)?BST_CHECKED:BST_UNCHECKED,0); for(int j=0;j<5;++j){int width=GetPrivateProfileIntW(L"Columns",std::to_wstring(j).c_str(),0,path);if(width>=35&&width<=4000)ListView_SetColumnWidth(list,j,width);}}
void restoreWindow(HWND h,int show){ if(settings.empty()){ShowWindow(h,show);return;} auto p=settings.c_str(); int w=GetPrivateProfileIntW(L"Window",L"Width",0,p),ht=GetPrivateProfileIntW(L"Window",L"Height",0,p); if(w>=820&&ht>=480&&w<=10000&&ht<=10000){int x=static_cast<int>(GetPrivateProfileIntW(L"Window",L"Left",0,p)),y=static_cast<int>(GetPrivateProfileIntW(L"Window",L"Top",0,p));RECT r{x,y,x+w,y+ht}; if(MonitorFromRect(&r,MONITOR_DEFAULTTONULL)){WINDOWPLACEMENT placement{sizeof(placement)};if(GetWindowPlacement(h,&placement)){placement.rcNormalPosition=r;placement.showCmd=SW_HIDE;SetWindowPlacement(h,&placement);}}} ShowWindow(h,GetPrivateProfileIntW(L"Window",L"Maximized",0,p)?SW_SHOWMAXIMIZED:show);}

void begin(){
    auto root=getText(source); std::error_code ec; if(!std::filesystem::is_directory(root,ec)){error(L"Select an accessible source folder.");return;}
    bool recurse=SendMessageW(recursive,BM_GETCHECK,0,0)==BST_CHECKED;
    int i=static_cast<int>(SendMessageW(workers,CB_GETCURSEL,0,0)); unsigned n=i>=0&&i<4?1u<<i:4;
    saveSettings(); applied=false; displayed.clear(); viewOrder.clear(); sortColumn=0; ascending=true; operationStatus.clear(); ListView_DeleteAllItems(list); state=std::make_unique<ScanState>(); started=std::chrono::steady_clock::now();
    busy=true; closing=false; enable(); SendMessageW(progress,PBM_SETPOS,0,0);SetWindowTextW(status,L"Discovering MP4 files...");
    try {job=std::thread([root,recurse,n]{ScanFolder(root,recurse,n,*state);});}
    catch(const std::exception&){busy=false;enable();error(L"Cannot start scan thread.");return;}
    SetTimer(win,1,100,nullptr);
}
void appendRow(const ScanRow& row,int i,size_t actual){auto stamp=row.ocr.timestamp;auto proposed=row.ocr.proposedName;auto original=row.path.wstring();auto result=actual<operationStatus.size()&&!operationStatus[actual].empty()?operationStatus[actual]:(row.ocr.ok()?std::wstring(L"OK"):row.ocr.error); auto number=std::to_wstring(actual+1); LVITEMW item{};item.mask=LVIF_TEXT;item.iItem=i;item.pszText=stamp.data();int index=ListView_InsertItem(list,&item); if(index>=0){ListView_SetItemText(list,index,1,proposed.data());ListView_SetItemText(list,index,2,original.data());ListView_SetItemText(list,index,3,result.data());ListView_SetItemText(list,index,4,number.data());}}
std::wstring sortKey(size_t i){const auto& r=displayed[i];switch(sortColumn){case 1:return r.ocr.proposedName;case 2:return r.path.wstring();case 3:return i<operationStatus.size()&&!operationStatus[i].empty()?operationStatus[i]:(r.ocr.ok()?L"OK":r.ocr.error);default:return r.ocr.timestamp;}}
void refreshRows(){viewOrder.clear();for(size_t i=0;i<displayed.size();++i)viewOrder.push_back(i);std::stable_sort(viewOrder.begin(),viewOrder.end(),[](size_t a,size_t b){if(sortColumn==4)return ascending?a<b:a>b; if(sortColumn==0&&displayed[a].ocr.ok()!=displayed[b].ocr.ok())return displayed[a].ocr.ok(); auto ka=sortKey(a),kb=sortKey(b);return ascending?ka<kb:ka>kb;}); SendMessageW(list,WM_SETREDRAW,FALSE,0);ListView_DeleteAllItems(list);for(size_t i=0;i<viewOrder.size();++i)appendRow(displayed[viewOrder[i]],static_cast<int>(i),viewOrder[i]);SendMessageW(list,WM_SETREDRAW,TRUE,0);InvalidateRect(list,nullptr,TRUE);if(!viewOrder.empty())ListView_EnsureVisible(list,0,FALSE);}
void fill(){displayed=state->rows;sortColumn=0;ascending=true;refreshRows();size_t ok=0;for(auto& row:displayed)if(row.ocr.ok())++ok;
    auto ms=std::chrono::duration_cast<std::chrono::milliseconds>(std::chrono::steady_clock::now()-started).count();
    std::wstring summary=(state->cancelled?L"Cancelled | ":L"Finished | ")+std::to_wstring(state->rows.size())+L" processed | "+std::to_wstring(ok)+L" OK | "+std::to_wstring(state->rows.size()-ok)+L" failed | "+std::to_wstring(ms/1000)+L"."+std::to_wstring((ms%1000)/100)+L" seconds";
    SetWindowTextW(status,summary.c_str()); if(!state->error.empty())error(state->error);
}
std::wstring timing(size_t done,size_t total){auto seconds=std::chrono::duration<double>(std::chrono::steady_clock::now()-started).count(); auto result=std::to_wstring(done)+L" / "+std::to_wstring(total)+L" | "+std::to_wstring(total?100*done/total:0)+L"% | "+std::to_wstring(static_cast<long long>(seconds))+L"s elapsed"; if(done&&total>done)result+=L" | ~"+std::to_wstring(static_cast<long long>(seconds*(total-done)/done+0.5))+L"s remaining"; return result;}
void tick(){if(!busy)return;
    if(operating){auto done=opDone.load(),total=displayed.size(); for(size_t v=0;v<viewOrder.size();++v){size_t a=viewOrder[v];if(a<done){ListView_SetItemText(list,static_cast<int>(v),3,operationStatus[a].data());auto pathText=displayed[a].path.wstring();ListView_SetItemText(list,static_cast<int>(v),2,pathText.data());if(a+1==done&&SendMessageW(autoScroll,BM_GETCHECK,0,0)==BST_CHECKED)ListView_EnsureVisible(list,static_cast<int>(v),FALSE);}}SendMessageW(progress,PBM_SETPOS,total?static_cast<int>(1000.0*done/total):0,0); if(opFinished){KillTimer(win,1);job.join();busy=false;operating=false; for(auto& value:operationStatus)if(value.empty())value=L"Not processed";int top=ListView_GetTopIndex(list);refreshRows();if(!viewOrder.empty()){if(SendMessageW(autoScroll,BM_GETCHECK,0,0)==BST_CHECKED&&done){auto it=std::find(viewOrder.begin(),viewOrder.end(),done-1);if(it!=viewOrder.end())ListView_EnsureVisible(list,static_cast<int>(it-viewOrder.begin()),FALSE);}else ListView_EnsureVisible(list,top,FALSE);}auto elapsed=std::chrono::duration<double>(std::chrono::steady_clock::now()-started).count();opSummary+=L" | "+std::to_wstring(static_cast<long long>(elapsed*10)/10)+L"."+std::to_wstring(static_cast<long long>(elapsed*10)%10)+L" seconds";SetWindowTextW(status,opSummary.c_str()); if(closing){saveSettings();DestroyWindow(win);return;}enable(); MessageBoxW(win,(opSummary+L"\nLog: "+logPath).c_str(),L"File operation",MB_OK|MB_ICONINFORMATION);return;}SetWindowTextW(status,(std::wstring(opCancel?L"Cancelling | ":L"Processing | ")+timing(done,total)).c_str());return;}
    auto total=state->total.load(), done=state->completed.load();SendMessageW(progress,PBM_SETPOS,total?static_cast<int>(1000.0*done/total):0,0);
    if(state->done.load()){KillTimer(win,1);job.join();busy=false;if(closing){saveSettings();DestroyWindow(win);return;}fill();enable();return;}
    std::vector<ScanRow> pending; {std::lock_guard lock(state->pendingMutex);pending.swap(state->pending);} for(auto& row:pending){appendRow(row,static_cast<int>(displayed.size()),displayed.size());viewOrder.push_back(displayed.size());displayed.push_back(std::move(row));} if(!pending.empty()&&SendMessageW(autoScroll,BM_GETCHECK,0,0)==BST_CHECKED)ListView_EnsureVisible(list,static_cast<int>(displayed.size()-1),FALSE);
    SetWindowTextW(status,(std::wstring(state->cancel?L"Cancelling | ":L"Scanning | ")+timing(done,total)).c_str());
}
// Stage copies under a unique temporary name; publish without replacement only after success.
DWORD copySafely(const std::filesystem::path& sourcePath,const std::filesystem::path& target){
    DWORD attributes=GetFileAttributesW(target.c_str()); if(attributes!=INVALID_FILE_ATTRIBUTES)return ERROR_FILE_EXISTS;
    GUID id{}; if(FAILED(CoCreateGuid(&id)))return ERROR_GEN_FAILURE;
    wchar_t token[40]{}; if(!StringFromGUID2(id,token,40))return ERROR_GEN_FAILURE;
    auto temp=target.parent_path()/(std::wstring(L".trailcam-")+token+L".partial");
    HANDLE reserved=CreateFileW(temp.c_str(),GENERIC_WRITE,0,nullptr,CREATE_NEW,FILE_ATTRIBUTE_NORMAL,nullptr);
    if(reserved==INVALID_HANDLE_VALUE)return GetLastError(); CloseHandle(reserved);
    if(!CopyFileW(sourcePath.c_str(),temp.c_str(),FALSE)){DWORD e=GetLastError();DeleteFileW(temp.c_str());return e;}
    if(!MoveFileExW(temp.c_str(),target.c_str(),0)){DWORD e=GetLastError();DeleteFileW(temp.c_str());return e;}return 0;
}
// Convert Windows UTF-16 paths to UTF-8 without deprecated codecvt.
std::string utf8(const std::wstring& text){
    if(text.empty())return {};
    int n=WideCharToMultiByte(CP_UTF8,WC_ERR_INVALID_CHARS,text.data(),static_cast<int>(text.size()),nullptr,0,nullptr,nullptr);
    if(n<=0)throw std::runtime_error("UTF-8 conversion failed");
    std::string out(static_cast<size_t>(n),'\0');
    if(WideCharToMultiByte(CP_UTF8,WC_ERR_INVALID_CHARS,text.data(),static_cast<int>(text.size()),out.data(),n,nullptr,nullptr)!=n)throw std::runtime_error("UTF-8 conversion failed");
    return out;
}
void applyFiles(){namespace fs=std::filesystem; bool rename=renameMode(); fs::path dest; std::error_code ec;
    if(!rename){
        fs::path base=getText(destination);
        if(base.empty()||!fs::is_directory(base,ec)||ec){error(L"Select an existing destination folder.");return;}
        dest=effectiveDestination();
        if(dest.empty()){error(L"Select a named source folder, or turn off source-named destination subfolder.");return;}
        auto d=fs::weakly_canonical(dest,ec);if(ec){error(L"Cannot resolve destination.");return;}
        auto root=fs::canonical(getText(source),ec);if(ec){error(L"Cannot resolve source folder.");return;}
        if(isWithin(d,root)){error(L"Choose a destination outside the selected source folder.");return;}
        for(const auto& r:displayed){if(fs::equivalent(r.path.parent_path(),d,ec)&&!ec){error(L"Choose a destination outside the source video folders.");return;}ec.clear();}
        dest=d;
    }
    std::wstring prompt=rename?L"Rename valid recordings in their original folders? Existing names will never be overwritten. This may break existing Movavi projects.":L"Copy valid recordings into:\n"+dest.wstring()+L"\n\nOriginal videos will remain untouched. Existing names will never be overwritten.";
    if(MessageBoxW(win,prompt.c_str(),L"Confirm file operation",MB_YESNO|MB_ICONWARNING|MB_DEFBUTTON2)!=IDYES)return;
    if(settings.empty()){error(L"Cannot locate local settings/log folder.");return;}
    if(!rename){fs::create_directories(dest,ec);if(ec||!fs::is_directory(dest,ec)||ec){error(L"Cannot create destination folder.");return;}}
    saveSettings(); SYSTEMTIME t{};GetLocalTime(&t);wchar_t name[120]{};swprintf_s(name,L"operations-%04u%02u%02u-%02u%02u%02u-%03u-%lu.csv",static_cast<unsigned>(t.wYear),static_cast<unsigned>(t.wMonth),static_cast<unsigned>(t.wDay),static_cast<unsigned>(t.wHour),static_cast<unsigned>(t.wMinute),static_cast<unsigned>(t.wSecond),static_cast<unsigned>(t.wMilliseconds),GetCurrentProcessId());logPath=(settings.parent_path()/name).wstring();
    operationStatus.assign(displayed.size(),L"");opDone=0;opFinished=false;opCancel=false;operating=true;busy=true;applied=true;started=std::chrono::steady_clock::now();enable();SendMessageW(progress,PBM_SETPOS,0,0);
    try{job=std::thread([rename,dest]{size_t good=0,skipped=0,failed=0;try{std::ofstream log{std::filesystem::path(logPath),std::ios::binary};if(!log)throw std::runtime_error("Cannot open operation log");log<<"Action,OriginalPath,TargetPath,Result\r\n"<<std::flush;if(!log)throw std::runtime_error("Operation log write failed"); auto write=[&](const std::wstring& a,const std::wstring& b,const std::wstring& c){log<<utf8(std::wstring(rename?L"Rename":L"Copy")+L",\""+a+L"\",\""+b+L"\",\""+c+L"\"\r\n")<<std::flush;if(!log)throw std::runtime_error("Operation log write failed");};
        for(size_t i=0;i<displayed.size()&&!opCancel;++i){auto& r=displayed[i]; auto& result=operationStatus[i]; if(!r.ocr.ok()){result=L"Skipped: OCR error";++skipped;write(r.path.wstring(),L"",result);}else{auto target=(rename?r.path.parent_path():dest)/r.ocr.proposedName; if(rename&&r.path==target){result=L"Already named";++skipped;write(r.path.wstring(),target.wstring(),result);}else{write(r.path.wstring(),target.wstring(),L"START");DWORD err=rename?(MoveFileExW(r.path.c_str(),target.c_str(),0)?0:GetLastError()):copySafely(r.path,target); if(!err){result=rename?L"Renamed":L"Copied";++good;if(rename)r.path=target;}else if(err==ERROR_ALREADY_EXISTS||err==ERROR_FILE_EXISTS){result=L"Skipped: name exists";++skipped;}else{result=L"Failed: Windows error "+std::to_wstring(err);++failed;}write(state->rows[i].path.wstring(),target.wstring(),result);}}++opDone;}
        opSummary=std::wstring(opCancel?L"Cancelled | ":L"Finished | ")+std::to_wstring(good)+(rename?L" renamed | ":L" copied | ")+std::to_wstring(skipped)+L" skipped | "+std::to_wstring(failed)+L" failed";
    }catch(const std::exception& e){std::string a=e.what();opSummary=L"Stopped: "+std::wstring(a.begin(),a.end())+L". Check log before retrying.";}catch(...){opSummary=L"Unexpected file operation error. Check log.";}opFinished=true;});}catch(...){busy=false;operating=false;applied=false;enable();error(L"Cannot start file operation.");return;}SetTimer(win,1,100,nullptr);
}
void exportCsv(){
    IFileSaveDialog* dlg=nullptr;
    if(FAILED(CoCreateInstance(CLSID_FileSaveDialog,nullptr,CLSCTX_INPROC_SERVER,IID_PPV_ARGS(&dlg)))){error(L"Cannot open CSV export dialog.");return;}
    DWORD flags=0; dlg->GetOptions(&flags); dlg->SetOptions(flags|FOS_FORCEFILESYSTEM|FOS_PATHMUSTEXIST|FOS_OVERWRITEPROMPT|FOS_NOCHANGEDIR);
    COMDLG_FILTERSPEC filters[]={{L"CSV files (*.csv)",L"*.csv"}};
    dlg->SetFileTypes(1,filters); dlg->SetDefaultExtension(L"csv"); dlg->SetFileName(L"TrailCam-Cpp-Results.csv");
    wchar_t folder[32768]{};
    if(!settings.empty())GetPrivateProfileStringW(L"Folders",L"CsvExport",L"",folder,32768,settings.c_str());
    else wcscpy_s(folder,L"");
    setDialogFolder(dlg,folder);
    std::wstring file;
    if(SUCCEEDED(dlg->Show(win))){IShellItem* item=nullptr;if(SUCCEEDED(dlg->GetResult(&item))){PWSTR path=nullptr;if(SUCCEEDED(item->GetDisplayName(SIGDN_FILESYSPATH,&path))){file=path;CoTaskMemFree(path);}item->Release();}}
    dlg->Release();
    if(file.empty())return;
    if(_wcsicmp(std::filesystem::path(file).extension().c_str(),L".csv")!=0){error(L"Choose a .csv filename.");return;}
    try{ExportCsv(file,state->rows);if(!settings.empty())WritePrivateProfileStringW(L"Folders",L"CsvExport",std::filesystem::path(file).parent_path().c_str(),settings.c_str());MessageBoxW(win,L"Scan CSV exported. File operations, if any, are recorded separately.",L"TrailCam Organizer",MB_OK|MB_ICONINFORMATION);}catch(const std::exception& e){std::string a=e.what();error(std::wstring(a.begin(),a.end()));}
}
LRESULT CALLBACK proc(HWND h,UINT msg,WPARAM wp,LPARAM lp){switch(msg){
case WM_CREATE:{win=h;font=static_cast<HFONT>(GetStockObject(DEFAULT_GUI_FONT));sourceLabel=control(L"STATIC",L"Source folder:",0);source=control(L"EDIT",L"",ES_AUTOHSCROLL|WS_TABSTOP,SOURCEEDIT,WS_EX_CLIENTEDGE);browse=control(L"BUTTON",L"Browse...",WS_TABSTOP,BROWSE);destLabel=control(L"STATIC",L"Destination:",0);destination=control(L"EDIT",L"",ES_AUTOHSCROLL|WS_TABSTOP,0,WS_EX_CLIENTEDGE);destBrowse=control(L"BUTTON",L"Browse...",WS_TABSTOP,DEST);modeLabel=control(L"STATIC",L"File operation:",0);mode=control(L"COMBOBOX",L"",CBS_DROPDOWNLIST|WS_TABSTOP,MODE);SendMessageW(mode,CB_ADDSTRING,0,reinterpret_cast<LPARAM>(L"Copy to destination"));SendMessageW(mode,CB_ADDSTRING,0,reinterpret_cast<LPARAM>(L"Rename in place"));SendMessageW(mode,CB_SETCURSEL,0,0);process=control(L"BUTTON",L"Process Files...",WS_TABSTOP,PROCESS);recursive=control(L"BUTTON",L"Include subfolders",BS_AUTOCHECKBOX|WS_TABSTOP,RECURSIVE);SendMessageW(recursive,BM_SETCHECK,BST_CHECKED,0);workersLabel=control(L"STATIC",L"Worker threads:",0);workers=control(L"COMBOBOX",L"",CBS_DROPDOWNLIST|WS_VSCROLL|WS_TABSTOP);for(auto t:{L"1",L"2",L"4",L"8"})SendMessageW(workers,CB_ADDSTRING,0,reinterpret_cast<LPARAM>(t));SendMessageW(workers,CB_SETCURSEL,2,0);scan=control(L"BUTTON",L"Scan Files",WS_TABSTOP,SCAN);cancel=control(L"BUTTON",L"Cancel",WS_TABSTOP,CANCEL);save=control(L"BUTTON",L"Export CSV",WS_TABSTOP,SAVE);list=control(WC_LISTVIEWW,L"",LVS_REPORT|LVS_SINGLESEL|LVS_SHOWSELALWAYS|WS_TABSTOP,0,WS_EX_CLIENTEDGE);ListView_SetExtendedListViewStyle(list,LVS_EX_FULLROWSELECT|LVS_EX_GRIDLINES|LVS_EX_DOUBLEBUFFER);const wchar_t* titles[]={L"Recording timestamp",L"Proposed filename",L"File path",L"Status / error",L"Row"};int widths[]={170,210,500,210,60};for(int i=0;i<5;++i){LVCOLUMNW c{};c.mask=LVCF_TEXT|LVCF_WIDTH;c.pszText=const_cast<wchar_t*>(titles[i]);c.cx=widths[i];ListView_InsertColumn(list,i,&c);}int columnOrder[]={4,0,1,2,3};ListView_SetColumnOrderArray(list,5,columnOrder);progress=control(PROGRESS_CLASSW,L"",PBS_SMOOTH);SendMessageW(progress,PBM_SETRANGE32,0,1000);status=control(L"STATIC",L"Ready. Scan first, then review and process files.",0);autoScroll=control(L"BUTTON",L"Auto-scroll",BS_AUTOCHECKBOX|WS_TABSTOP,AUTOSCROLL);openDest=control(L"BUTTON",L"Open destination",WS_TABSTOP,OPENDEST);openLog=control(L"BUTTON",L"Open operation log",WS_TABSTOP,OPENLOG);about=control(L"BUTTON",L"About",WS_TABSTOP,ABOUT);settingsButton=control(L"BUTTON",L"Settings...",WS_TABSTOP,SETTINGSBTN);profileLabel=control(L"STATIC",L"Camera profile:",0);profileCombo=control(L"COMBOBOX",L"",CBS_DROPDOWNLIST|WS_VSCROLL|WS_TABSTOP,MAINPROFILE);sourceSubfolder=control(L"BUTTON",L"Create source-named destination subfolder",BS_AUTOCHECKBOX|WS_TABSTOP,SOURCESUBFOLDER);SendMessageW(sourceSubfolder,BM_SETCHECK,BST_CHECKED,0);loadSettings();loadOcr();loadProfiles();showProfile();enable();return 0;}
case WM_SIZE:if(list&&wp!=SIZE_MINIMIZED)layout();return 0;
case WM_EXITSIZEMOVE:RedrawWindow(h,nullptr,nullptr,RDW_INVALIDATE|RDW_ERASE|RDW_ALLCHILDREN|RDW_UPDATENOW);return 0;
case WM_GETMINMAXINFO:{auto m=reinterpret_cast<MINMAXINFO*>(lp);m->ptMinTrackSize={820,480};return 0;}
case WM_COMMAND:switch(LOWORD(wp)){case MAINPROFILE:if(!busy&&HIWORD(wp)==CBN_SELCHANGE)selectMainProfile();break;case SETTINGSBTN:if(!busy){auto c=GetOcrConfig();auto profiles=cameraProfiles;auto name=activeProfile;if(configui::show(h,c,profiles,name)){if(!saveProfiles(profiles,name)){error(L"Could not save camera profiles. Settings were not applied.");break;}cameraProfiles=std::move(profiles);activeProfile=name;SetOcrConfig(c);saveOcr();showProfile();invalidateScan();}}break;case OPENDEST:if(!busy){auto p=effectiveDestination();std::error_code ec;if(renameMode()||p.empty()||!std::filesystem::is_directory(p,ec))p=getText(destination);if(p.empty()||reinterpret_cast<INT_PTR>(ShellExecuteW(h,L"open",p.c_str(),nullptr,nullptr,SW_SHOWNORMAL))<=32)error(L"Cannot open destination folder.");}break;case OPENLOG:if(!busy&&!logPath.empty()&&reinterpret_cast<INT_PTR>(ShellExecuteW(h,L"open",logPath.c_str(),nullptr,nullptr,SW_SHOWNORMAL))<=32)error(L"Cannot open operation log.");break;case ABOUT:MessageBoxW(h,L"TrailCam Organizer 1.0.0.0\nNative Windows x64 application\nFFmpeg + Tesseract OCR\nScan, review, copy or rename trail camera recordings.",L"About TrailCam Organizer",MB_OK|MB_ICONINFORMATION);break;case BROWSE:if(!busy)choose(source);break;case DEST:if(!busy)choose(destination);break;case MODE:if(!busy)enable();break;case RECURSIVE:if(HIWORD(wp)==BN_CLICKED&&state&&!busy){applied=true;enable();}break;case SOURCEEDIT:if(HIWORD(wp)==EN_CHANGE&&state&&!busy){applied=true;enable();}break;case PROCESS:if(!busy&&!applied&&state)applyFiles();break;case SCAN:if(!busy)begin();break;case CANCEL:if(busy){if(operating)opCancel=true;else state->cancel=true;EnableWindow(cancel,FALSE);}break;case SAVE:if(!busy&&state)exportCsv();break;}return 0;
case WM_NOTIFY:if(reinterpret_cast<NMHDR*>(lp)->hwndFrom==list&&reinterpret_cast<NMHDR*>(lp)->code==LVN_COLUMNCLICK&&!busy){int c=reinterpret_cast<NMLISTVIEW*>(lp)->iSubItem;if(c==sortColumn)ascending=!ascending;else{sortColumn=c;ascending=true;}refreshRows();return 0;}if(reinterpret_cast<NMHDR*>(lp)->hwndFrom==list&&reinterpret_cast<NMHDR*>(lp)->code==NM_DBLCLK&&!operating){int i=ListView_GetNextItem(list,-1,LVNI_SELECTED);if(i>=0&&static_cast<size_t>(i)<viewOrder.size()){auto rc=ShellExecuteW(h,L"open",displayed[viewOrder[i]].path.c_str(),nullptr,nullptr,SW_SHOWNORMAL);if(reinterpret_cast<INT_PTR>(rc)<=32)error(L"Cannot open video.");}}return 0;
case WM_TIMER:tick();return 0;
case WM_CLOSE:if(busy){closing=true;if(operating)opCancel=true;else state->cancel=true;EnableWindow(cancel,FALSE);return 0;}saveSettings();DestroyWindow(h);return 0;
case WM_DESTROY:PostQuitMessage(0);return 0;
}return DefWindowProcW(h,msg,wp,lp);}
}
int APIENTRY wWinMain(HINSTANCE inst,HINSTANCE,LPWSTR,int show){
    HRESULT hr=CoInitializeEx(nullptr,COINIT_APARTMENTTHREADED); INITCOMMONCONTROLSEX cc{sizeof(cc),ICC_LISTVIEW_CLASSES|ICC_PROGRESS_CLASS};InitCommonControlsEx(&cc);
    WNDCLASSW wc{};wc.lpfnWndProc=proc;wc.hInstance=inst;wc.lpszClassName=L"TrailCamOrganizerPhase4";wc.hCursor=LoadCursorW(nullptr,IDC_ARROW);wc.hbrBackground=reinterpret_cast<HBRUSH>(COLOR_WINDOW+1);wc.hIcon=LoadIconW(inst,MAKEINTRESOURCEW(107));if(!wc.hIcon)wc.hIcon=LoadIconW(nullptr,IDI_APPLICATION);RegisterClassW(&wc);
    HWND h=CreateWindowW(wc.lpszClassName,L"TrailCam Organizer - 1.0.0.0",WS_OVERLAPPEDWINDOW|WS_CLIPCHILDREN,CW_USEDEFAULT,CW_USEDEFAULT,1200,700,nullptr,nullptr,inst,nullptr);if(!h){if(SUCCEEDED(hr))CoUninitialize();return 1;}restoreWindow(h,show);UpdateWindow(h);MSG m{};while(GetMessageW(&m,nullptr,0,0)>0){TranslateMessage(&m);DispatchMessageW(&m);}if(job.joinable()){if(operating)opCancel=true;else state->cancel=true;job.join();}if(SUCCEEDED(hr))CoUninitialize();return static_cast<int>(m.wParam);
}
