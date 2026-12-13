#pragma once
#include <numeric>
#include <set>

// A permutation maps new rows to old rows. Undo uses its inverse, so neither
// history nor sorting ever makes a second permanent copy of the editing plans.
namespace ordering {
// Keep the original on-disk v3 values stable.
enum class Mode { Name=0, Date=1, Manual=2, NameDown=3, DateDown=4 };
inline bool Descending(Mode m){return m==Mode::NameDown||m==Mode::DateDown;}
inline Mode Column(Mode m){
 return m==Mode::NameDown?Mode::Name:m==Mode::DateDown?Mode::Date:m;
}
inline Mode Next(Mode current,Mode column){
 if(current==column&&column==Mode::Name)return Mode::NameDown;
 if(current==column&&column==Mode::Date)return Mode::DateDown;
 return column;
}
inline int Format(Mode m){return Descending(m)?4:m==Mode::Name?2:3;}
inline const wchar_t* Description(Mode m){
 switch(m){
 case Mode::Name:return L"Filename (A to Z)";
 case Mode::NameDown:return L"Filename (Z to A)";
 case Mode::Date:return L"Date (Oldest First)";
 case Mode::DateDown:return L"Date (Newest First)";
 default:return L"Manual Order";
 }
}
inline const wchar_t* SortTip(Mode active,Mode column){
 if(column==Mode::Name){
  if(active==Mode::Name)return L"Filename A to Z. Click for Z to A.";
  if(active==Mode::NameDown)return L"Filename Z to A. Click for A to Z.";
  return L"Sort by filename, A to Z.";
 }
 if(active==Mode::Date)return L"Oldest first. Click for newest first.";
 if(active==Mode::DateDown)return L"Newest first. Click for oldest first.";
 return L"Sort oldest first by MP4 creation time. Uses file modification time if unavailable.";
}
using Rows=std::vector<int>;
inline Rows Identity(int n){Rows p(n);std::iota(p.begin(),p.end(),0);return p;}
inline Rows Inverse(const Rows& p){
 Rows q(p.size(),-1);
 for(int i=0;i<int(p.size());++i){
  int j=p[i];
  if(j<0||j>=int(p.size())||q[j]!=-1)throw std::runtime_error("Invalid queue permutation");
  q[j]=i;
 }
 return q;
}
inline Rows Move(std::vector<unsigned char> selected,bool down){
 int n=int(selected.size());
 auto p=Identity(n);
 for(int j=1;j<n;++j){
  int i=down?n-1-j:j,neighbor=down?i+1:i-1;
  if(selected[i]&&!selected[neighbor]){
   std::swap(p[i],p[neighbor]);std::swap(selected[i],selected[neighbor]);
  }
 }
 return p;
}
inline Rows Drop(const std::vector<unsigned char>& selected,int slot){
 Rows rows;
 for(int i=0;i<int(selected.size());++i)if(!selected[i]&&i<slot)rows.push_back(i);
 for(int i=0;i<int(selected.size());++i)if(selected[i])rows.push_back(i);
 for(int i=0;i<int(selected.size());++i)if(!selected[i]&&i>=slot)rows.push_back(i);
 return rows;
}
// Read the MP4 movie header's UTC creation time without decoding media.
// Support 32/64-bit boxes and mvhd v0/v1. Skip mdat by size, bound every read,
// and return zero for unsupported, malformed or unset timestamps.
inline uint64_t MovieTime(std::istream& stream,uint64_t size){
 auto read=[&](uint64_t at,int bytes,uint64_t& value){
  if(at>size||size-at<uint64_t(bytes))return false;
  unsigned char b[8]{};
  if(!stream.seekg(std::streamoff(at))||!stream.read(reinterpret_cast<char*>(b),bytes))return false;
  value=0;for(int i=0;i<bytes;++i)value=value*256+b[i];
  return true;
 };
 uint64_t pos=0,end=size;
 bool movie=false;
 for(int boxes=0;boxes<4096&&end-pos>=8;++boxes){
  uint64_t len=0,type=0,header=8;
  if(!read(pos,4,len)||!read(pos+4,4,type))return 0;
  if(len==1){if(end-pos<16||!read(pos+8,8,len))return 0;header=16;}
  else if(!len)len=end-pos;
  if(len<header||len>end-pos)return 0;
  if(!movie&&type==0x6d6f6f76){movie=true;end=pos+len;pos+=header;continue;} // moov
  if(movie&&type==0x6d766864){ // mvhd
   uint64_t version=0,seconds=0;
   if(len-header<8||!read(pos+header,1,version)||version>1)return 0;
   if(len-header<(version?12u:8u)||!read(pos+header+4,version?8:4,seconds))return 0;
   if(!seconds||seconds>255485145599ULL)return 0;
   constexpr uint64_t epoch=uint64_t((std::chrono::sys_days{std::chrono::year{1904}/1/1}
      -std::chrono::sys_days{std::chrono::year{1601}/1/1}).count())*86400;
   return (seconds+epoch)*10000000ULL; // Windows FILETIME units
  }
  pos+=len;
 }
 return 0;
}
}
