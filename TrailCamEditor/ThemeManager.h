// TrailCam Editor dark control painting
#pragma once
// UI-thread-only, reusable Win32 theme helpers. No undocumented UxTheme ordinals.
#include <windows.h>
#include <commctrl.h>
#include <uxtheme.h>
#include <dwmapi.h>
#include <algorithm>
#include <string>
#include <vector>
#pragma comment(lib,"UxTheme.lib")
#pragma comment(lib,"Dwmapi.lib")
#pragma comment(lib,"Comctl32.lib")
namespace trailcam::ui {
inline bool requestedDark=false;
inline bool HighContrast(){HIGHCONTRASTW hc{};hc.cbSize=sizeof(hc);return SystemParametersInfoW(SPI_GETHIGHCONTRAST,sizeof(hc),&hc,0)&&(hc.dwFlags&HCF_HIGHCONTRASTON);}
inline bool Dark(){return requestedDark&&!HighContrast();}
constexpr COLORREF Background=RGB(32,32,32), Field=RGB(45,45,45), Button=RGB(56,56,56), Border=RGB(78,78,78), Text=RGB(235,235,235), Muted=RGB(157,157,157), Selection=RGB(27,76,118), Hover=RGB(70,70,70), Accent=RGB(61,139,210);
// Flat control chrome, shared by TCO and TCE. Keep a visible keyboard-focus cue.
constexpr COLORREF FocusBorder=RGB(100,157,208), DisabledBorder=RGB(63,63,63), Divider=RGB(60,60,60);
struct Brushes {HBRUSH bg=CreateSolidBrush(Background), field=CreateSolidBrush(Field), button=CreateSolidBrush(Button);~Brushes(){if(bg)DeleteObject(bg);if(field)DeleteObject(field);if(button)DeleteObject(button);}};
inline Brushes& GetBrushes(){static Brushes b;return b;}
inline void Fill(HDC dc,const RECT& r,COLORREF c){SetDCBrushColor(dc,c);FillRect(dc,&r,static_cast<HBRUSH>(GetStockObject(DC_BRUSH)));}
inline void Frame(HDC dc,const RECT& r,COLORREF c){SetDCBrushColor(dc,c);FrameRect(dc,&r,static_cast<HBRUSH>(GetStockObject(DC_BRUSH)));}
inline std::wstring TextOf(HWND h){int n=GetWindowTextLengthW(h);std::wstring s(static_cast<size_t>(n)+1,L'\0');GetWindowTextW(h,s.data(),n+1);s.resize(n);return s;}
inline bool ClassIs(HWND h,const wchar_t* name){wchar_t c[64]{};GetClassNameW(h,c,64);return lstrcmpiW(c,name)==0;}
inline COLORREF ControlBorder(HWND h){
 bool enabled=IsWindowEnabled(h)!=FALSE;auto p=GetParent(h);
 if(p&&ClassIs(p,L"ComboBox")&&!IsWindowEnabled(p))enabled=false;
 auto focus=GetFocus();return !enabled?DisabledBorder:(focus==h||(focus&&IsChild(h,focus)))?FocusBorder:Border;
}
// Retain native frame metrics and scrollbars. Only recolor the outer edge rings;
// never change styles, window dimensions, client contents or hit testing.
inline void PaintFlatWindowEdge(HWND h){
 if(!IsWindowVisible(h))return;
 auto ex=GetWindowLongPtrW(h,GWL_EXSTYLE),style=GetWindowLongPtrW(h,GWL_STYLE);
 if(!(ex&(WS_EX_CLIENTEDGE|WS_EX_STATICEDGE))&&!(style&WS_BORDER))return;
 RECT wr{},cr{};if(!GetWindowRect(h,&wr)||!GetClientRect(h,&cr))return;
 POINT a{cr.left,cr.top};if(!ClientToScreen(h,&a))return;
 // Left/top offsets reflect the actual DPI-scaled nonclient edge. Cap the
 // measurement at the expected edge width to avoid painting a left scrollbar.
 int maxEdge=(ex&WS_EX_CLIENTEDGE)?(std::max)(2,GetSystemMetrics(SM_CXEDGE)):1;
 int x=(std::min)(maxEdge,(std::max)(0,static_cast<int>(a.x-wr.left)));
 int y=(std::min)(maxEdge,(std::max)(0,static_cast<int>(a.y-wr.top)));
 if(!x||!y)return;
 RECT r{0,0,wr.right-wr.left,wr.bottom-wr.top};if(r.right<=2*x||r.bottom<=2*y)return;
 auto dc=GetWindowDC(h);if(!dc)return;
 int saved=SaveDC(dc);if(!saved){ReleaseDC(h,dc);return;}
 // Clip away everything except the outer bands, including native scrollbars.
 ExcludeClipRect(dc,x,y,r.right-x,r.bottom-y);
 Fill(dc,r,Field);Frame(dc,r,ControlBorder(h));
 RestoreDC(dc,saved);ReleaseDC(h,dc);
}
inline void Caption(HWND h){BOOL value=Dark()?TRUE:FALSE;DwmSetWindowAttribute(h,20,&value,sizeof(value));}
inline bool ColorMessage(UINT msg,WPARAM wp,LPARAM lp,LRESULT& result){
 if(!Dark())return false;
 if(msg!=WM_CTLCOLORSTATIC&&msg!=WM_CTLCOLOREDIT&&msg!=WM_CTLCOLORLISTBOX&&msg!=WM_CTLCOLORBTN&&msg!=WM_CTLCOLORDLG)return false;
 auto dc=reinterpret_cast<HDC>(wp);auto control=reinterpret_cast<HWND>(lp);
 bool field=msg==WM_CTLCOLOREDIT||msg==WM_CTLCOLORLISTBOX||ClassIs(control,L"Edit")||ClassIs(control,L"ComboBox");
 bool enabled=IsWindowEnabled(control)!=FALSE;auto parent=GetParent(control);if(parent&&ClassIs(parent,L"ComboBox")&&!IsWindowEnabled(parent))enabled=false;
 SetTextColor(dc,enabled?Text:Muted);SetBkMode(dc,OPAQUE);SetBkColor(dc,field?Field:Background);
 result=reinterpret_cast<LRESULT>(field?GetBrushes().field:GetBrushes().bg);return true;
}
inline bool ParentMessage(HWND h,UINT msg,WPARAM wp,LPARAM lp,LRESULT& result){
 if(ColorMessage(msg,wp,lp,result))return true;
 if(msg==WM_ERASEBKGND&&Dark()){RECT r{};GetClientRect(h,&r);Fill(reinterpret_cast<HDC>(wp),r,Background);result=1;return true;}
 if(msg==WM_MEASUREITEM){auto m=reinterpret_cast<MEASUREITEMSTRUCT*>(lp);if(m&&m->CtlType==ODT_COMBOBOX){HDC dc=GetDC(h);auto old=SelectObject(dc,GetStockObject(DEFAULT_GUI_FONT));TEXTMETRICW tm{};GetTextMetricsW(dc,&tm);SelectObject(dc,old);ReleaseDC(h,dc);m->itemHeight=static_cast<UINT>(tm.tmHeight+4);result=TRUE;return true;}}
 if(msg==WM_DRAWITEM){auto d=reinterpret_cast<DRAWITEMSTRUCT*>(lp);if(!d||d->CtlType!=ODT_COMBOBOX)return false;
  const bool dark=Dark(), disabled=(d->itemState&(ODS_DISABLED|ODS_GRAYED))||!IsWindowEnabled(d->hwndItem), selected=(d->itemState&ODS_SELECTED)!=0;
  COLORREF bg=dark?(disabled?Background:selected?Selection:Field):GetSysColor(disabled?COLOR_BTNFACE:selected?COLOR_HIGHLIGHT:COLOR_WINDOW);
  COLORREF fg=dark?(disabled?Muted:Text):GetSysColor(disabled?COLOR_GRAYTEXT:selected?COLOR_HIGHLIGHTTEXT:COLOR_WINDOWTEXT);
  Fill(d->hDC,d->rcItem,bg);std::wstring s;
  if(d->itemID!=static_cast<UINT>(-1)){auto n=SendMessageW(d->hwndItem,CB_GETLBTEXTLEN,d->itemID,0);if(n!=CB_ERR&&n>=0){s.resize(static_cast<size_t>(n)+1);auto got=SendMessageW(d->hwndItem,CB_GETLBTEXT,d->itemID,reinterpret_cast<LPARAM>(s.data()));if(got!=CB_ERR)s.resize(static_cast<size_t>(got));else s.clear();}}
  auto r=d->rcItem;r.left+=3;r.right-=2;SetBkMode(d->hDC,TRANSPARENT);SetTextColor(d->hDC,fg);DrawTextW(d->hDC,s.c_str(),-1,&r,DT_SINGLELINE|DT_VCENTER|DT_NOPREFIX|DT_END_ELLIPSIS);
  if((d->itemState&ODS_FOCUS)&&!(d->itemState&ODS_NOFOCUSRECT))DrawFocusRect(d->hDC,&d->rcItem);result=TRUE;return true;
 }
 return false;
}
// Buttons keep their native window class, keyboard handling, BM_* state and accessibility.
inline void PaintButton(HWND h,HDC dc){RECT r{};GetClientRect(h,&r);auto style=GetWindowLongPtrW(h,GWL_STYLE);auto type=style&BS_TYPEMASK;
 bool check=type==BS_CHECKBOX||type==BS_AUTOCHECKBOX||type==BS_3STATE||type==BS_AUTO3STATE||type==BS_RADIOBUTTON||type==BS_AUTORADIOBUTTON;
 auto state=SendMessageW(h,BM_GETSTATE,0,0);bool enabled=IsWindowEnabled(h)!=FALSE, focus=GetFocus()==h, pressed=(state&BST_PUSHED)!=0;
 POINT pt{};GetCursorPos(&pt);ScreenToClient(h,&pt);bool hover=PtInRect(&r,pt)!=FALSE;
 Fill(dc,r,check?Background:!enabled?Field:pressed?Selection:hover?Hover:Button);
 if(!check)Frame(dc,r,ControlBorder(h));
 auto label=TextOf(h);auto old=SelectObject(dc,reinterpret_cast<HFONT>(SendMessageW(h,WM_GETFONT,0,0)));SetBkMode(dc,TRANSPARENT);SetTextColor(dc,enabled?Text:Muted);
 RECT tr=r;tr.left+=5;tr.right-=5;
 if(check){int side=(std::min)(15L,(std::max)(10L,r.bottom-6));RECT mark{3,(r.bottom-side)/2,3+side,(r.bottom+side)/2};auto checked=SendMessageW(h,BM_GETCHECK,0,0);
  if(type==BS_RADIOBUTTON||type==BS_AUTORADIOBUTTON){
   mark.bottom=mark.top+side;
   int saved=SaveDC(dc);
   if(saved){
    SelectObject(dc,GetStockObject(DC_PEN));
    SelectObject(dc,GetStockObject(DC_BRUSH));
    SetDCPenColor(dc,!enabled?DisabledBorder:checked==BST_CHECKED?Accent:focus?FocusBorder:Muted);
    SetDCBrushColor(dc,Field);
    Ellipse(dc,mark.left,mark.top,mark.right,mark.bottom);
    if(checked==BST_CHECKED){
     SelectObject(dc,GetStockObject(NULL_PEN));
     SetDCBrushColor(dc,enabled?Accent:Muted);
     int inset=side/4;
     Ellipse(dc,mark.left+inset,mark.top+inset,mark.right-inset,mark.bottom-inset);
    }
    RestoreDC(dc,saved);
   }
  }else{
   Fill(dc,mark,Field);Frame(dc,mark,enabled?Border:DisabledBorder);if(checked==BST_CHECKED){HPEN pen=CreatePen(PS_SOLID,2,enabled?Accent:Muted);auto prev=SelectObject(dc,pen);MoveToEx(dc,mark.left+3,mark.top+side/2,nullptr);LineTo(dc,mark.left+side/2,mark.bottom-4);LineTo(dc,mark.right-3,mark.top+3);SelectObject(dc,prev);DeleteObject(pen);}else if(checked==BST_INDETERMINATE){RECT mid=mark;InflateRect(&mid,-4,-4);Fill(dc,mid,Muted);}
  }
  tr.left=mark.right+5;}
 UINT flags=DT_SINGLELINE|DT_VCENTER|DT_END_ELLIPSIS|(check?DT_LEFT:DT_CENTER);if(SendMessageW(h,WM_QUERYUISTATE,0,0)&UISF_HIDEACCEL)flags|=DT_HIDEPREFIX;DrawTextW(dc,label.c_str(),-1,&tr,flags);
 if(focus&&enabled&&!(SendMessageW(h,WM_QUERYUISTATE,0,0)&UISF_HIDEFOCUS)){RECT f=r;InflateRect(&f,-3,-3);DrawFocusRect(dc,&f);}if(old)SelectObject(dc,old);
}
// Cover the native combo arrow in dark mode; the edit child and item list
// remain native controls. Draw after native paint so keyboard/dropdown behavior stays intact.
inline void PaintComboChrome(HWND h,HDC dc){COMBOBOXINFO ci{};ci.cbSize=sizeof(ci);if(!GetComboBoxInfo(h,&ci))return;RECT r=ci.rcButton;if(IsRectEmpty(&r))return;
 bool enabled=IsWindowEnabled(h)!=FALSE;
 // Protect the text rectangle alone. The old bounding union also
 // protected the bright native seam between the field and arrow.
 RECT client{};GetClientRect(h,&client);
 int saved=SaveDC(dc);
 if(saved){
  if(!IsRectEmpty(&ci.rcItem))
   ExcludeClipRect(dc,ci.rcItem.left,ci.rcItem.top,ci.rcItem.right,ci.rcItem.bottom);
  Fill(dc,client,enabled?Field:Background);
  RestoreDC(dc,saved);
 }
 Fill(dc,r,enabled?Button:Field);Frame(dc,r,enabled?Divider:DisabledBorder);
 int x=(r.left+r.right)/2,y=(r.top+r.bottom)/2;HPEN pen=CreatePen(PS_SOLID,1,enabled?Text:Muted);if(pen){auto old=SelectObject(dc,pen);MoveToEx(dc,x-4,y-2,nullptr);LineTo(dc,x,y+2);LineTo(dc,x+4,y-2);SelectObject(dc,old);DeleteObject(pen);}
 Frame(dc,client,ControlBorder(h));
}

// Windows paints the blank header space independently of column custom draw.
// Measure actual item rectangles so reordering, resizing and scrolling work.
inline void PaintHeaderTail(HWND header,HDC dc){
 RECT tail{};
 if(!GetClientRect(header,&tail))return;
 int count=Header_GetItemCount(header);
 if(count<0)return;
 for(int i=0;i<count;++i){
  RECT cell{};
  if(!Header_GetItemRect(header,i,&cell))return;
  tail.left=(std::max)(tail.left,cell.right);
 }
 if(IsRectEmpty(&tail))return;
 Fill(dc,tail,Button);
 tail.top=tail.bottom-1;
 Fill(dc,tail,Divider);
}
inline LRESULT CALLBACK HeaderProc(HWND h,UINT msg,WPARAM wp,LPARAM lp,UINT_PTR id,DWORD_PTR){
 if(msg==WM_NCDESTROY)RemoveWindowSubclass(h,HeaderProc,id);
 auto result=DefSubclassProc(h,msg,wp,lp);
 if((msg==WM_PAINT||msg==WM_PRINTCLIENT)&&Dark()){
  auto dc=msg==WM_PAINT?GetDC(h):reinterpret_cast<HDC>(wp);
  if(dc){
   int saved=SaveDC(dc);
   if(saved){PaintHeaderTail(h,dc);RestoreDC(dc,saved);}
   if(msg==WM_PAINT)ReleaseDC(h,dc);
  }
 }
 return result;
}
inline LRESULT CALLBACK ControlProc(HWND h,UINT msg,WPARAM wp,LPARAM lp,UINT_PTR id,DWORD_PTR){
 if(msg==WM_NCDESTROY){RemoveWindowSubclass(h,ControlProc,id);return DefSubclassProc(h,msg,wp,lp);}
 LRESULT color{};if(ColorMessage(msg,wp,lp,color))return color;
 bool button=ClassIs(h,L"Button") && (GetWindowLongPtrW(h,GWL_STYLE)&BS_TYPEMASK)!=BS_OWNERDRAW;bool lv=ClassIs(h,WC_LISTVIEWW);bool combo=ClassIs(h,L"ComboBox");
 bool progress=ClassIs(h,PROGRESS_CLASSW);
 bool framed=combo||lv||progress||ClassIs(h,L"Edit")||ClassIs(h,L"ComboLBox")||ClassIs(h,L"ListBox");
 if(button&&Dark()){
  if(msg==WM_ERASEBKGND)return 1;
  if(msg==WM_PAINT){PAINTSTRUCT p{};auto dc=BeginPaint(h,&p);PaintButton(h,dc);EndPaint(h,&p);return 0;}
  if(msg==WM_PRINTCLIENT){PaintButton(h,reinterpret_cast<HDC>(wp));return 0;}
  if(msg==WM_MOUSEMOVE){TRACKMOUSEEVENT t{sizeof(t),TME_LEAVE,h,0};TrackMouseEvent(&t);}
 }
 if(lv&&msg==WM_NOTIFY&&Dark()){
  auto hdr=reinterpret_cast<NMHDR*>(lp);if(hdr&&hdr->hwndFrom==ListView_GetHeader(h)&&hdr->code==NM_CUSTOMDRAW){auto c=reinterpret_cast<NMCUSTOMDRAW*>(lp);if(c->dwDrawStage==CDDS_PREPAINT)return CDRF_NOTIFYITEMDRAW;
   if(c->dwDrawStage==CDDS_ITEMPREPAINT){auto r=c->rc;Fill(c->hdc,r,Button);RECT right{r.right-1,r.top,r.right,r.bottom},bottom{r.left,r.bottom-1,r.right,r.bottom};Fill(c->hdc,right,Divider);Fill(c->hdc,bottom,Divider);wchar_t text[256]{};HDITEMW item{};item.mask=HDI_TEXT|HDI_FORMAT;item.pszText=text;item.cchTextMax=256;Header_GetItem(hdr->hwndFrom,static_cast<int>(c->dwItemSpec),&item);r.left+=5;r.right-=5;SetBkMode(c->hdc,TRANSPARENT);SetTextColor(c->hdc,Text);DrawTextW(c->hdc,text,-1,&r,DT_SINGLELINE|DT_VCENTER|DT_END_ELLIPSIS|DT_NOPREFIX|((item.fmt&HDF_RIGHT)?DT_RIGHT:DT_LEFT));return CDRF_SKIPDEFAULT;}
  }
 }
 auto ret=DefSubclassProc(h,msg,wp,lp);
 if(framed&&Dark()&&(msg==WM_NCPAINT||msg==WM_PAINT||msg==WM_ENABLE||msg==WM_SETFOCUS||msg==WM_KILLFOCUS))PaintFlatWindowEdge(h);
 if(progress&&Dark()&&msg==WM_PAINT){auto dc=GetDC(h);if(dc){RECT r{};GetClientRect(h,&r);Frame(dc,r,Border);InflateRect(&r,-1,-1);if(!IsRectEmpty(&r))Frame(dc,r,Field);ReleaseDC(h,dc);}}
 if(combo&&Dark()){
  if(msg==WM_PAINT){auto dc=GetDC(h);if(dc){PaintComboChrome(h,dc);ReleaseDC(h,dc);}}
  if(msg==WM_PRINTCLIENT)PaintComboChrome(h,reinterpret_cast<HDC>(wp));
  if(msg==WM_ENABLE||msg==WM_SETFOCUS||msg==WM_KILLFOCUS||msg==CB_SETCURSEL)InvalidateRect(h,nullptr,FALSE);
 }
 if(button&&Dark()&&(msg==WM_MOUSEMOVE||msg==WM_MOUSELEAVE||msg==WM_ENABLE||msg==WM_SETFOCUS||msg==WM_KILLFOCUS||msg==WM_LBUTTONDOWN||msg==WM_LBUTTONUP||msg==WM_KEYDOWN||msg==WM_KEYUP||msg==BM_SETCHECK||msg==BM_SETSTATE||msg==WM_SETTEXT||msg==WM_UPDATEUISTATE))InvalidateRect(h,nullptr,FALSE);
 return ret;
}
inline DWORD ControlStyle(const wchar_t* cls,DWORD style){if(lstrcmpiW(cls,L"ComboBox")==0)style|=CBS_OWNERDRAWFIXED|CBS_HASSTRINGS;return style;}
inline void ApplyControl(HWND h){
 bool dark=Dark();
 if(ClassIs(h,L"ListBox"))SetWindowTheme(h,dark?L"DarkMode_Explorer":nullptr,nullptr);
 if(ClassIs(h,L"Button")||ClassIs(h,L"ComboBox")||ClassIs(h,WC_LISTVIEWW)||ClassIs(h,L"Edit")||ClassIs(h,PROGRESS_CLASSW)||ClassIs(h,L"ListBox")||ClassIs(h,L"ComboLBox"))SetWindowSubclass(h,ControlProc,1,0);
 if(ClassIs(h,L"ComboBox")){
  SetWindowTheme(h,dark?L"DarkMode_Explorer":nullptr,nullptr); // best-effort theme class; not a guaranteed OS contract
  COMBOBOXINFO ci{};ci.cbSize=sizeof(ci);if(GetComboBoxInfo(h,&ci)){if(ci.hwndItem&&ci.hwndItem!=h){SetWindowSubclass(ci.hwndItem,ControlProc,1,0);SetWindowTheme(ci.hwndItem,dark?L"DarkMode_Explorer":nullptr,nullptr);}if(ci.hwndList){SetWindowSubclass(ci.hwndList,ControlProc,1,0);SetWindowTheme(ci.hwndList,dark?L"DarkMode_Explorer":nullptr,nullptr);}}
 }else if(ClassIs(h,L"Edit")){SetWindowTheme(h,dark?L"DarkMode_Explorer":nullptr,nullptr);}
 else if(ClassIs(h,WC_LISTVIEWW)){
  SetWindowTheme(h,dark?L"DarkMode_Explorer":nullptr,nullptr);auto header=ListView_GetHeader(h);if(header){SetWindowSubclass(header,HeaderProc,2,0);SetWindowTheme(header,dark?L"DarkMode_Explorer":nullptr,nullptr);}
  ListView_SetBkColor(h,dark?Field:GetSysColor(COLOR_WINDOW));ListView_SetTextBkColor(h,dark?Field:GetSysColor(COLOR_WINDOW));ListView_SetTextColor(h,dark?Text:GetSysColor(COLOR_WINDOWTEXT));ListView_SetExtendedListViewStyleEx(h,LVS_EX_GRIDLINES,dark?0:LVS_EX_GRIDLINES);
 }else if(ClassIs(h,PROGRESS_CLASSW)){
  SetWindowTheme(h,dark?L"":nullptr,dark?L"":nullptr);SendMessageW(h,PBM_SETBKCOLOR,0,dark?Field:CLR_DEFAULT);SendMessageW(h,PBM_SETBARCOLOR,0,dark?Accent:CLR_DEFAULT);
 }else if(ClassIs(h,TOOLTIPS_CLASSW)){
  SetWindowTheme(h,dark?L"":nullptr,dark?L"":nullptr);SendMessageW(h,TTM_SETTIPBKCOLOR,dark?Field:GetSysColor(COLOR_INFOBK),0);SendMessageW(h,TTM_SETTIPTEXTCOLOR,dark?Text:GetSysColor(COLOR_INFOTEXT),0);
 }
}
inline BOOL CALLBACK ApplyChild(HWND h,LPARAM){ApplyControl(h);return TRUE;}
inline void ApplyWindow(HWND h){Caption(h);EnumChildWindows(h,ApplyChild,0);RedrawWindow(h,nullptr,nullptr,RDW_INVALIDATE|RDW_ERASE|RDW_ALLCHILDREN|RDW_FRAME);}

// Shared native modal prompt. Light mode and high contrast use the OS message box.
// Only explicitly supported button/icon/default combinations are customized.
struct PromptData { const wchar_t* caption; const wchar_t* text; HINSTANCE instance; UINT iconId; UINT flags; const wchar_t* affirmative=nullptr; const wchar_t* negative=nullptr; };
inline bool IsYesNo(const PromptData& a){return (a.flags&MB_TYPEMASK)==MB_YESNO||a.affirmative;}
inline INT_PTR CALLBACK PromptDialogProc(HWND h,UINT msg,WPARAM wp,LPARAM lp){
 if(msg==WM_INITDIALOG){
  auto a=reinterpret_cast<const PromptData*>(lp);if(!a){EndDialog(h,-1);return TRUE;}
  SetWindowLongPtrW(h,DWLP_USER,reinterpret_cast<LONG_PTR>(a));
  bool yesNo=IsYesNo(*a);
  int defaultId=yesNo?((a->flags&MB_DEFMASK)==MB_DEFBUTTON2?IDNO:IDYES):IDOK;
  if(yesNo&&!a->affirmative){if(auto menu=GetSystemMenu(h,FALSE))EnableMenuItem(menu,SC_CLOSE,MF_BYCOMMAND|MF_GRAYED);}
  SetWindowTextW(h,a->caption);
  auto font=reinterpret_cast<HFONT>(SendMessageW(h,WM_GETFONT,0,0));
  if(!font)font=static_cast<HFONT>(GetStockObject(DEFAULT_GUI_FONT));
  // Use dialog units, not hardcoded physical pixels, for display scaling.
  RECT units{0,0,4,8};MapDialogRect(h,&units);
  auto x=[&](int d){return MulDiv(d,units.right,4);};
  auto y=[&](int d){return MulDiv(d,units.bottom,8);};
  MONITORINFO mi{};mi.cbSize=sizeof(mi);
  if(!GetMonitorInfoW(MonitorFromWindow(GetParent(h),MONITOR_DEFAULTTONEAREST),&mi))SystemParametersInfoW(SPI_GETWORKAREA,0,&mi.rcWork,0);
  RECT wr{},cr{};GetWindowRect(h,&wr);GetClientRect(h,&cr);
  int frameW=static_cast<int>((wr.right-wr.left)-(cr.right-cr.left));
  int frameH=static_cast<int>((wr.bottom-wr.top)-(cr.bottom-cr.top));
  int workW=static_cast<int>(mi.rcWork.right-mi.rcWork.left),workH=static_cast<int>(mi.rcWork.bottom-mi.rcWork.top);
  int preferred=a->iconId||lstrlenW(a->text)>90?290:225;
  int width=(std::min)(x(preferred),(std::max)(x(100),workW-frameW-x(12)));
  bool hasIcon=a->iconId||(a->flags&MB_ICONMASK);
  int margin=x(10),textX=hasIcon?x(36):margin,textW=(std::max)(1,width-textX-margin);
  RECT measure{0,0,textW,0};auto dc=GetDC(h);
  if(dc){auto old=SelectObject(dc,font);DrawTextW(dc,a->text,-1,&measure,DT_CALCRECT|DT_WORDBREAK|DT_NOPREFIX|DT_EDITCONTROL);if(old)SelectObject(dc,old);ReleaseDC(h,dc);}
  int desired=(std::max)(y(30),static_cast<int>(measure.bottom)+y(6));
  int maxBody=(std::max)(y(30),workH-frameH-y(50));
  bool longWord=false;int run=0;
  for(const wchar_t* p=a->text;*p;++p){if(*p==L' '||*p==L'\r'||*p==L'\n'||*p==L'\t')run=0;else if(++run>55){longWord=true;break;}}
  bool scroll=desired>maxBody||measure.right>textW||!dc||longWord;
  int body=scroll?(std::min)((std::max)(desired,y(110)),maxBody):desired;
  int height=body+y(38);
  SetWindowPos(h,nullptr,mi.rcWork.left+(workW-width-frameW)/2,mi.rcWork.top+(workH-height-frameH)/2,width+frameW,height+frameH,SWP_NOZORDER|SWP_NOACTIVATE);
  auto child=[&](const wchar_t* cls,const wchar_t* label,DWORD style,int left,int top,int w,int ht,int id){
   auto c=CreateWindowExW(0,cls,label,WS_CHILD|WS_VISIBLE|style,left,top,w,ht,h,reinterpret_cast<HMENU>(static_cast<INT_PTR>(id)),a->instance,nullptr);
   if(c)SendMessageW(c,WM_SETFONT,reinterpret_cast<WPARAM>(font),FALSE);return c;
  };
  if(hasIcon){
   HICON image{};
   if(a->iconId)image=static_cast<HICON>(LoadImageW(a->instance,MAKEINTRESOURCEW(a->iconId),IMAGE_ICON,0,0,LR_SHARED|LR_DEFAULTSIZE));
   else switch(a->flags&MB_ICONMASK){case MB_ICONERROR:image=LoadIconW(nullptr,MAKEINTRESOURCEW(32513));break;case MB_ICONQUESTION:image=LoadIconW(nullptr,MAKEINTRESOURCEW(32514));break;case MB_ICONWARNING:image=LoadIconW(nullptr,MAKEINTRESOURCEW(32515));break;case MB_ICONINFORMATION:image=LoadIconW(nullptr,MAKEINTRESOURCEW(32516));break;}
   auto icon=child(L"STATIC",L"",SS_ICON,margin,y(10),x(20),y(20),-1);
   if(icon&&image)SendMessageW(icon,STM_SETICON,reinterpret_cast<WPARAM>(image),0);
  }
  HWND content{};
  if(scroll){std::wstring lines;for(const wchar_t* p=a->text;*p;++p){if(*p==L'\r')continue;if(*p==L'\n')lines+=L'\r';lines+=*p;}
   content=child(L"EDIT",lines.c_str(),ES_MULTILINE|ES_READONLY|ES_AUTOVSCROLL|WS_VSCROLL|WS_TABSTOP,textX,y(10),textW,body,701);
  }else content=child(L"STATIC",a->text,SS_LEFT|SS_NOPREFIX,textX,y(10),textW,body,701);
  auto makeButton=[&](int id,const wchar_t* label,int left){return child(L"BUTTON",label,(id==defaultId?BS_DEFPUSHBUTTON:BS_PUSHBUTTON)|WS_TABSTOP,left,body+y(16),x(55),y(14),id);};
  HWND first{},second{};
  if(a->affirmative){
   first=makeButton(IDYES,a->affirmative,width-margin-x(177));
   second=makeButton(IDNO,a->negative,width-margin-x(116));
   if(!makeButton(IDCANCEL,L"Cancel",width-margin-x(55))){EndDialog(h,-1);return TRUE;}
  }else if(yesNo){first=makeButton(IDYES,L"&Yes",width-margin-x(116));second=makeButton(IDNO,L"&No",width-margin-x(55));}
  else first=makeButton(IDOK,L"OK",width-margin-x(55));
  if(!content||!first||(yesNo&&!second)){EndDialog(h,-1);return TRUE;}
  ApplyWindow(h);SendMessageW(h,DM_SETDEFID,defaultId,0);SetFocus(defaultId==IDNO?second:first);
  if(scroll)SendMessageW(content,EM_SETSEL,0,0);
  if(!a->iconId)MessageBeep(a->flags&MB_ICONMASK);
  return FALSE;
 }
 auto a=reinterpret_cast<const PromptData*>(GetWindowLongPtrW(h,DWLP_USER));
 if(msg==WM_COMMAND&&a){int id=LOWORD(wp);if(IsYesNo(*a)){
   if(id==IDYES||id==IDNO||(id==IDCANCEL&&a->affirmative)){EndDialog(h,id);return TRUE;}
   if(id==IDCANCEL||id==IDOK)return TRUE; // native Yes/No has no Cancel button
  }else if(id==IDOK||id==IDCANCEL){EndDialog(h,IDOK);return TRUE;}}
 if(msg==WM_CLOSE){if(a&&a->affirmative)EndDialog(h,IDCANCEL);else if(a&&!IsYesNo(*a))EndDialog(h,IDOK);return TRUE;}
 if(msg==WM_SETTINGCHANGE||msg==WM_SYSCOLORCHANGE){ApplyWindow(h);return TRUE;}
 LRESULT themed{};
 if(ParentMessage(h,msg,wp,lp,themed)){
  // Dialog color messages return the brush directly (not DWLP_MSGRESULT).
  if(msg>=WM_CTLCOLORMSGBOX&&msg<=WM_CTLCOLORSTATIC)return static_cast<INT_PTR>(themed);
  return TRUE;
 }
 return FALSE;
}
inline INT_PTR ShowDarkPrompt(HWND owner,HINSTANCE instance,UINT iconId,const wchar_t* caption,const wchar_t* text,UINT flags,const wchar_t* yes=nullptr,const wchar_t* no=nullptr){
 if(!Dark())return -1;
 // Standard (not extended) DLGTEMPLATE, followed by empty menu/class/title,
 // point size, and a UTF-16 typeface. No item templates; created at init.
 constexpr DWORD style=WS_POPUP|WS_CAPTION|WS_SYSMENU|DS_MODALFRAME|DS_SETFONT|WS_CLIPCHILDREN;
 alignas(DWORD) WORD tpl[]={static_cast<WORD>(style&0xffff),static_cast<WORD>(style>>16),0,0,0,0,0,290,220,0,0,0,9,L'S',L'e',L'g',L'o',L'e',L' ',L'U',L'I',0};
 PromptData data{caption,text,instance,iconId,flags,yes,no};
 return DialogBoxIndirectParamW(instance,reinterpret_cast<const DLGTEMPLATE*>(tpl),owner,PromptDialogProc,reinterpret_cast<LPARAM>(&data));
}
inline bool ShowDarkAbout(HWND owner,HINSTANCE instance,UINT iconId,const wchar_t* caption,const wchar_t* text){
 return ShowDarkPrompt(owner,instance,iconId,caption,text,MB_OK)==IDOK;
}
// Drop-in wrapper for the message-box styles used by TCO. Unknown styles stay
// native so future TCE prompts cannot silently lose a button or other semantics.
inline int Message(HWND owner,const wchar_t* text,const wchar_t* caption,UINT flags){
 UINT type=flags&MB_TYPEMASK,icon=flags&MB_ICONMASK,def=flags&MB_DEFMASK;
 bool supported=(type==MB_OK||type==MB_YESNO)&&(icon==0||icon==MB_ICONERROR||icon==MB_ICONQUESTION||icon==MB_ICONWARNING||icon==MB_ICONINFORMATION)
  &&(def==MB_DEFBUTTON1||(type==MB_YESNO&&def==MB_DEFBUTTON2))&&!(flags&~(MB_TYPEMASK|MB_ICONMASK|MB_DEFMASK));
 if(Dark()&&supported){auto result=ShowDarkPrompt(owner,GetModuleHandleW(nullptr),0,caption,text,flags);
  if((type==MB_OK&&result==IDOK)||(type==MB_YESNO&&(result==IDYES||result==IDNO)))return static_cast<int>(result);}
 return MessageBoxW(owner,text,caption,flags);
}
}
