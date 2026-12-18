#include<algorithm>
#include<cmath>
using namespace std;
extern "C" void render(float* p,int* f,int count,float* buf,int w,int h){
for(int j=0;j<count;j++,f+=3){
auto a=p+6*f[0],b=p+6*f[1],c=p+6*f[2];
float u=b[0]-a[0],v=b[1]-a[1],s=c[0]-a[0],t=c[1]-a[1],den=u*t-v*s;
if(abs(den)<1e-7)continue;
for(int y=max(0,(int)min({a[1],b[1],c[1]}));y<=min(float(h-1),max({a[1],b[1],c[1]}));y++)
for(int x=max(0,(int)min({a[0],b[0],c[0]}));x<=min(float(w-1),max({a[0],b[0],c[0]}));x++){
float l=((x-a[0])*t-(y-a[1])*s)/den,m=(u*(y-a[1])-v*(x-a[0]))/den,r=1-l-m;
if(l<0||m<0||r<0)continue;
auto pt=buf+4*(y*w+x);
if(pt[0]<a[2]*r+b[2]*l+c[2]*m)for(int k=0;k<4;k++)pt[k]=a[k+2]*r+b[k+2]*l+c[k+2]*m;
}}}
