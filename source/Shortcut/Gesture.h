#pragma once
#include <windows.h>

// All state is local to the hook thread. Only a candidate click has a stored
// start position. It is discarded as soon as the click resolves.
enum class Result { pass, block, toggle, resumeDrag, finishDrag };
struct Gesture {
    bool pending=false;
    DWORD start=0;
    POINT at{};
    LONG dx=5,dy=5;
    DWORD hold=550;
    void clear(){pending=false;at={};start=0;}
    bool moved(POINT p) const {
        return p.x-at.x>=dx || at.x-p.x>=dx || p.y-at.y>=dy || at.y-p.y>=dy;
    }
    Result expire(DWORD now) {
        if(!pending || DWORD(now-start)<hold)return Result::pass;
        clear();return Result::resumeDrag;
    }
    Result input(UINT event,POINT pos,DWORD now,bool ctrlOnly,bool injected) {
        if(injected)return Result::pass;
        if(event==WM_MBUTTONDOWN){
            if(pending)return Result::block;
            if(!ctrlOnly)return Result::pass;
            pending=true;at=pos;start=now;return Result::block;
        }
        if(!pending)return Result::pass;
        if(event==WM_MBUTTONUP){
            const bool isClick=!moved(pos) && DWORD(now-start)<hold;
            clear();return isClick?Result::toggle:Result::finishDrag;
        }
        if((event==WM_MOUSEMOVE && moved(pos)) || event==WM_LBUTTONDOWN ||
           event==WM_RBUTTONDOWN || event==WM_XBUTTONDOWN){
            clear();return Result::resumeDrag;
        }
        return Result::pass;
    }
};
inline bool shortcutModifiers(bool ctrl,bool shift,bool alt,bool windows){
    return ctrl && !shift && !alt && !windows;
}
inline bool switchAllowed(bool busy,ULONGLONG last,ULONGLONG now,DWORD interval){
    return !busy && (!last || now-last>interval);
}
