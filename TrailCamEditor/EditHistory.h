#pragma once
#include <deque>

// Included after EditPlan. One operation stores just the affected plan, even
// for a 20,000-clip session. Paths remain stable when the queue is renumbered.
namespace edits {
struct Step {
 ordering::Rows order;
 ordering::Mode oldMode{},newMode{};
 std::wstring action, path;
 EditPlan before, after;
 Ms position=0, oldDefault=0, newDefault=0;
 bool bufferChange=false, advance=false;
};
inline bool Same(const EditPlan& a,const EditPlan& b){
 return a.length==b.length && a.buffer==b.buffer && a.arrival==b.arrival &&
  a.departure==b.departure && a.active==b.active && a.pending==b.pending &&
  a.state==b.state && a.touched==b.touched &&
  std::equal(a.gaps.begin(),a.gaps.end(),b.gaps.begin(),b.gaps.end(),
   [](Interval x,Interval y){return x.a==y.a&&x.b==y.b;});
}
class History {
 std::deque<Step> steps;
 size_t cursor=0;
public:
 static constexpr size_t limit=100;
 const Step* Peek(bool redo)const{
  if(redo)return cursor<steps.size()?&steps[cursor]:nullptr;
  return cursor?&steps[cursor-1]:nullptr;
 }
 void Clear(){steps.clear();cursor=0;}
 void Branch(){while(steps.size()>cursor)steps.pop_back();}
 void Push(Step change){
  Branch();
  steps.push_back(std::move(change));
  if(steps.size()>limit)steps.pop_front();
  cursor=steps.size();
 }
 // Advance only after the target has been validated and applied.
 void Commit(bool redo){if(Peek(redo)){if(redo)++cursor;else --cursor;}}
 template<class Predicate> void ForgetIf(Predicate shouldForget){
  size_t kept=0;
  for(size_t i=0;i<cursor;++i)if(!shouldForget(steps[i]))++kept;
  std::erase_if(steps,shouldForget);
  cursor=kept;
 }
 std::wstring Label(bool redo)const{
  auto s=Peek(redo);
  std::wstring label=redo?L"Redo":L"Undo";
  if(s)label+=L" "+s->action;
  return label;
 }
};
}
