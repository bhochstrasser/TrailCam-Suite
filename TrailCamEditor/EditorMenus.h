#pragma once
#include "ThemeManager.h"
#include <cwctype>

// Recreate the menu tree to reset native popup drawing and layout.
namespace editorMenus {
namespace ui=trailcam::ui;
constexpr UINT Toggle=4101;
struct Item { std::wstring label; bool bar; };
inline std::vector<Item> items;
inline const Item* Find(ULONG_PTR key){
 return key && key<=items.size()?&items[key-1]:nullptr;
}
// Read owner-drawn captions from the current generation until the replacement
// is complete. Newly appended Recent entries are ordinary Unicode strings.
inline HMENU CopyTree(HMENU source,bool bar,bool dark,std::vector<Item>& next){
 HMENU dest=bar?CreateMenu():CreatePopupMenu();
 if(!dest)return nullptr;
 auto fail=[&]()->HMENU{DestroyMenu(dest);return nullptr;};
 if(dark){
  MENUINFO info{};info.cbSize=sizeof(info);info.fMask=MIM_BACKGROUND;
  info.hbrBack=ui::GetBrushes().bg;
  if(!SetMenuInfo(dest,&info))return fail();
 }
 int count=GetMenuItemCount(source);
 if(count<0)return fail();
 for(int i=0;i<count;++i){
  MENUITEMINFOW m{};m.cbSize=sizeof(m);
  m.fMask=MIIM_FTYPE|MIIM_STATE|MIIM_ID|MIIM_DATA|MIIM_SUBMENU;
  if(!GetMenuItemInfoW(source,i,TRUE,&m))return fail();
  m.fState&=~MFS_HILITE;
  std::wstring label;
  if(!(m.fType&MFT_SEPARATOR)){
   if(m.fType&MFT_OWNERDRAW){
    auto item=Find(m.dwItemData);
    if(!item)return fail();
    label=item->label;
   }else{
    MENUITEMINFOW text{};text.cbSize=sizeof(text);text.fMask=MIIM_STRING;
    if(!GetMenuItemInfoW(source,i,TRUE,&text))return fail();
    label.resize(static_cast<size_t>(text.cch)+1);
    text.dwTypeData=label.data();++text.cch;
    if(!GetMenuItemInfoW(source,i,TRUE,&text))return fail();
    label.resize(text.cch);
   }
   if(dark){
    next.push_back({label,bar});
    m.fType|=MFT_OWNERDRAW;
    m.dwItemData=next.size();
   }else{
    m.fType=MFT_STRING;
    m.dwItemData=0;
    m.fMask|=MIIM_STRING;
    m.dwTypeData=label.data();
    m.cch=static_cast<UINT>(label.size());
   }
  }
  if(m.hSubMenu){
   auto child=CopyTree(m.hSubMenu,false,dark,next);
   if(!child)return fail();
   m.hSubMenu=child;
   m.fMask&=~MIIM_ID; // Popup IDs may refer to the previous submenu.
  }
  if(!InsertMenuItemW(dest,i,TRUE,&m)){
   if(m.hSubMenu)DestroyMenu(m.hSubMenu);
   return fail();
  }
 }
 return dest;
}
inline void Refresh(HWND window,HMENU& file,HMENU& recent){
 auto old=GetMenu(window);
 if(!old)return;
 std::vector<Item> next;
 auto menu=CopyTree(old,true,ui::Dark(),next);
 if(!menu)return;
 auto newFile=GetSubMenu(menu,0);
 auto newRecent=newFile?GetSubMenu(newFile,5):nullptr;
 auto edit=GetSubMenu(menu,1);
 if(!newRecent||!edit){DestroyMenu(menu);return;}
 CheckMenuItem(edit,Toggle,MF_BYCOMMAND|(ui::requestedDark?MF_CHECKED:MF_UNCHECKED));
 // SetMenu may synchronously measure or draw the new menu.
 items.swap(next);
 if(!SetMenu(window,menu)){
  items.swap(next);
  DestroyMenu(menu);
  return;
 }
 file=newFile;
 recent=newRecent;
 DestroyMenu(old);
 DrawMenuBar(window);
}
inline bool Handle(HWND window,UINT msg,WPARAM w,LPARAM l,LRESULT& result){
 if(items.empty())return false;
 if(msg==WM_MENUCHAR){
  auto menu=reinterpret_cast<HMENU>(l);
  for(int i=0;i<GetMenuItemCount(menu);++i){
   MENUITEMINFOW m{};m.cbSize=sizeof(m);m.fMask=MIIM_DATA|MIIM_STATE;
   if(!GetMenuItemInfoW(menu,i,TRUE,&m)||(m.fState&MFS_DISABLED))continue;
   auto item=Find(m.dwItemData);
   if(!item)continue;
   auto& s=item->label;
   for(size_t j=0;j+1<s.size();++j){
    if(s[j]!=L'&')continue;
    if(s[++j]==L'&')continue;
    if(std::towupper(s[j])==std::towupper(LOWORD(w))){
     result=MAKELRESULT(i,MNC_EXECUTE);return true;
    }
   }
  }
  return false;
 }
 if(msg!=WM_MEASUREITEM&&msg!=WM_DRAWITEM)return false;
 auto measure=msg==WM_MEASUREITEM?reinterpret_cast<MEASUREITEMSTRUCT*>(l):nullptr;
 auto draw=msg==WM_DRAWITEM?reinterpret_cast<DRAWITEMSTRUCT*>(l):nullptr;
 if((measure?measure->CtlType:draw->CtlType)!=ODT_MENU)return false;
 auto item=Find(measure?measure->itemData:draw->itemData);
 if(!item)return false;
 auto dc=measure?GetDC(window):draw->hDC;
 if(!dc)return false;
 int saved=SaveDC(dc);
 NONCLIENTMETRICSW metrics{};metrics.cbSize=sizeof(metrics);
 auto font=SystemParametersInfoW(SPI_GETNONCLIENTMETRICS,sizeof(metrics),&metrics,0)
  ?CreateFontIndirectW(&metrics.lfMenuFont):nullptr;
 SelectObject(dc,font?static_cast<HGDIOBJ>(font):GetStockObject(DEFAULT_GUI_FONT));
 const auto& s=item->label;
 auto tab=s.find(L'\t');
 auto main=s.substr(0,tab);
 auto key=tab==s.npos?std::wstring():s.substr(tab+1);
 int pad=GetSystemMetrics(SM_CXMENUCHECK)+6;
 if(measure){
  SIZE a{},b{};
  GetTextExtentPoint32W(dc,main.c_str(),static_cast<int>(main.size()),&a);
  GetTextExtentPoint32W(dc,key.c_str(),static_cast<int>(key.size()),&b);
  measure->itemWidth=std::min<int>(a.cx+b.cx+(item->bar?6:3*pad),GetSystemMetrics(SM_CXSCREEN)*2/3);
  measure->itemHeight=std::max<int>(GetSystemMetrics(SM_CYMENU),a.cy+(item->bar?2:8));
 }else{
  auto r=draw->rcItem;
  auto state=draw->itemState;
  ui::Fill(dc,r,state&(ODS_SELECTED|ODS_HOTLIGHT)?ui::Selection:ui::Background);
  SetBkMode(dc,TRANSPARENT);
  SetTextColor(dc,state&(ODS_DISABLED|ODS_GRAYED)?ui::Muted:ui::Text);
  if(state&ODS_CHECKED){
   RECT mark=r;mark.right=r.left+pad;
   DrawTextW(dc,L"\u2713",1,&mark,DT_SINGLELINE|DT_VCENTER|DT_CENTER);
  }
  UINT flags=DT_SINGLELINE|DT_VCENTER|((state&ODS_NOACCEL)?DT_HIDEPREFIX:0);
  if(!item->bar){r.left+=pad;r.right-=pad;}
  if(!key.empty()){
   DrawTextW(dc,key.c_str(),-1,&r,flags|DT_RIGHT);
   SIZE size{};GetTextExtentPoint32W(dc,key.c_str(),static_cast<int>(key.size()),&size);
   r.right-=size.cx+8;
  }
  DrawTextW(dc,main.c_str(),-1,&r,flags|DT_END_ELLIPSIS|(item->bar?DT_CENTER:DT_LEFT));
 }
 RestoreDC(dc,saved);
 if(font)DeleteObject(font);
 if(measure)ReleaseDC(window,dc);
 result=TRUE;return true;
}
}
