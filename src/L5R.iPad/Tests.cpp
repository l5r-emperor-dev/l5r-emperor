#include "Table.hpp"
#include <cmath>
#include <cstdlib>
#include <iostream>
using namespace emperor;
#define CHECK(expr) do {if(!(expr)){std::cerr<<#expr<<" failed\n";return EXIT_FAILURE;}}while(false)
int main(){
 for(bool reduced:{false,true}){
 Table t;t.reduced=reduced;
 auto centre=[&](int i){auto a=t.cards[i].shown;return project(a.p,a.z);};
 auto tap=[&](Point p){t.down(p);t.up(p);t.tick(1);};
 auto p=centre(3);tap(p); CHECK(t.selected==3);
 tap(centre(3)); CHECK(t.cards[3].shown.angle<.01);
 tap(p);tap(centre(3));CHECK(t.cards[3].shown.angle>1.5);
 p=centre(11);t.down(p);t.move({-200,-50});t.tick(.1);
 CHECK(centre(11).x<-180);CHECK((t.cards[11].shown.z>0)==!reduced);
 t.cancel();t.tick(1);CHECK(std::abs(centre(11).x-p.x)<.01);
 t.down(centre(5));t.tick(.5);t.up(centre(5));
 CHECK(t.focus==5 && centre(4).x<-200 && centre(5).x>200);
 tap({0,0});CHECK(t.focus==-1);
 tap({300,300});CHECK((t.fireTime<2)==!reduced);
 }
}
