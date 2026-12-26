// PP-OCRv6 inference, input is a top-down BGRA crop (no image files).
#define NOMINMAX
#include <windows.h>
#include <fcntl.h>
#include <io.h>
#include <algorithm>
#include <cmath>
#include <fstream>
#include <iostream>
#include <vector>
#include <string>
#ifdef __MINGW32__
#ifndef _stdcall
#define _stdcall __stdcall
#endif
#undef _Check_return_
#endif
#include "onnxruntime_c_api.h"
using namespace std;
static const OrtApi *api;
static OrtEnv *env;
static OrtSessionOptions *opts;
static OrtMemoryInfo *mem;
static void check(OrtStatus *s) {
    if(s) { api->ReleaseStatus(s); throw 1; }
}
static OrtSession *load(const wchar_t *name) {
    OrtSession *s;
    check(api->CreateSession(env,name,opts,&s));
    return s;
}
static vector<float> infer(OrtSession *s, vector<float> &pixels, int w,int h) {
    OrtValue *x=nullptr,*y=nullptr;
    int64_t dims[]={1,3,h,w};
    check(api->CreateTensorWithDataAsOrtValue(mem,pixels.data(),pixels.size()*sizeof(float),dims,4,ONNX_TENSOR_ELEMENT_DATA_TYPE_FLOAT,&x));
    const char *input="x",*output="fetch_name_0";
    check(api->Run(s,nullptr,&input,&x,1,&output,1,&y));
    OrtTensorTypeAndShapeInfo *shape;
    check(api->GetTensorTypeAndShape(y,&shape));
    size_t size;
    check(api->GetTensorShapeElementCount(shape,&size));
    float *scores;
    check(api->GetTensorMutableData(y,(void**)&scores));
    vector<float> result(scores,scores+size);
    api->ReleaseTensorTypeAndShapeInfo(shape);
    api->ReleaseValue(x); api->ReleaseValue(y);
    return result;
}
struct Box {int x,y,w,h;};
static int width,height;
static vector<unsigned char> image;
static vector<float> resize(Box b,int w,int h,int stride,bool det) {
    vector<float> v(3*stride*h);
    const float means[]={.485f,.456f,.406f},dev[]={.229f,.224f,.225f};
    for(int y=0;y<h;y++)for(int x=0;x<w;x++){
        float sx=clamp((x+.5f)*b.w/w-.5f,0.f,float(b.w-1));
        float sy=clamp((y+.5f)*b.h/h-.5f,0.f,float(b.h-1));
        int i=int(sx),j=int(sy);
        float dx=sx-i,dy=sy-j;
        for(int c=0;c<3;c++){
            auto read=[&](int a,int d){return image[((b.y+min(d,b.h-1))*width+b.x+min(a,b.w-1))*4+c];};
            float n=((1-dy)*((1-dx)*read(i,j)+dx*read(i+1,j))+dy*((1-dx)*read(i,j+1)+dx*read(i+1,j+1)))/255.f;
            v[(c*h+y)*stride+x]=det?(n-means[c])/dev[c]:n*2-1;
        }
    }
    return v;
}
static Box pad(int l,int t,int r,int b,int p){
    int x=max(0,l-p),y=max(0,t-p);
    return {x,y,min(width,r+p)-x,min(height,b+p)-y};
}
static vector<Box> regions(){
    vector<Box> boxes;
    if(height>50){
        float scale=min(1.f,960.f/max(width,height));
        int w=max(32,int(round(width*scale/32))*32),h=max(32,int(round(height*scale/32))*32);
        auto *det=load(L"det.onnx");
        auto data=resize({0,0,width,height},w,h,w,true);
        auto mask=infer(det,data,w,h);
        api->ReleaseSession(det);
        if(mask.size()!=size_t(w*h))throw 2;
        for(int i=0;i<w*h;i++){
            if(mask[i]<.30f)continue;
            int x=i%w,y=i/w,r=x,b=y;
            vector<int> q{i};float sum=mask[i];mask[i]=0;
            for(size_t j=0;j<q.size();j++){
                int a=q[j]%w,d=q[j]/w;
                x=min(x,a);y=min(y,d);r=max(r,a);b=max(b,d);
                for(int yy=max(0,d-1);yy<=min(h-1,d+1);yy++)
                    for(int xx=max(0,a-1);xx<=min(w-1,a+1);xx++){
                        int k=yy*w+xx;
                        if(mask[k]>=.30f){sum+=mask[k];mask[k]=0;q.push_back(k);}
                    }
            }
            if(r-x<3 || b-y<2 || sum/q.size()<.5f)continue;
            int p=int(.75*(r-x+1)*(b-y+1)/(r-x+b-y+2)*height/h+.5);
            boxes.push_back(pad(x*width/w,y*height/h,(r+1)*width/w,(b+1)*height/h,p));
            if(boxes.size()>128)throw 3;
        }
        sort(boxes.begin(),boxes.end(),[](Box a,Box b){return a.y<b.y;});
        for(size_t i=0,j;i<boxes.size();i=j){
            j=i+1;
            while(j<boxes.size() && boxes[j].y-boxes[i].y<boxes[i].h/2)++j;
            sort(boxes.begin()+i,boxes.begin()+j,[](Box a,Box b){return a.x<b.x;});
        }
    }
    if(boxes.empty()){
        int x=width,y=height,r=-1,b=-1;
        for(int j=0;j<height;j++)for(int i=0;i<width;i++){
            int delta=0;
            for(int c=0;c<3;c++)delta+=abs(int(image[(j*width+i)*4+c])-image[c]);
            if(delta>156){x=min(x,i);y=min(y,j);r=max(r,i);b=max(b,j);}
        }
        if(b>=y)boxes.push_back(pad(x,y,r+1,b+1,max(2,int((b-y+1)*.22))));
    }
    return boxes;
}
int main() try {
    SetErrorMode(SEM_FAILCRITICALERRORS|SEM_NOGPFAULTERRORBOX);
    _setmode(_fileno(stdin),_O_BINARY);
    cin.read((char*)&width,4);cin.read((char*)&height,4);
    if(width<1||height<1||width>16384||height>16384||width*height>32000000)return 2;
    image.resize(4*width*height);
    if(!cin.read((char*)image.data(),image.size()))return 3;
    auto dll=LoadLibraryExW(L"onnxruntime.dll",nullptr,LOAD_LIBRARY_SEARCH_APPLICATION_DIR|LOAD_LIBRARY_SEARCH_SYSTEM32);
    if(!dll)return 4;
    auto get=(decltype(&OrtGetApiBase))GetProcAddress(dll,"OrtGetApiBase");
    if(!get || !(api=get()->GetApi(ORT_API_VERSION)))return 5;
    check(api->CreateEnv(ORT_LOGGING_LEVEL_ERROR,"QuickDict",&env));
    check(api->CreateSessionOptions(&opts));
    check(api->SetIntraOpNumThreads(opts,2));
    check(api->SetInterOpNumThreads(opts,1));
    check(api->CreateCpuMemoryInfo(OrtArenaAllocator,OrtMemTypeDefault,&mem));
    ifstream keys("keys.txt");
    vector<string> alphabet{""};
    string key;
    while(getline(keys,key))alphabet.push_back(key);
    alphabet.push_back(" ");
    if(alphabet.size()!=18710)return 6;
    auto boxes=regions();
    auto *rec=load(L"rec.onnx");
    string out;
    for(auto b:boxes){
        int w=clamp(int(ceil(48.*b.w/b.h)),1,3072),stride=max(320,w);
        auto data=resize(b,w,48,stride,false);
        auto scores=infer(rec,data,stride,48);
        if(scores.size()%alphabet.size())return 7;
        size_t prev=0,count=0;double conf=0;
        string line;
        for(auto it=scores.begin();it!=scores.end();it+=alphabet.size()){
            auto best=max_element(it,it+alphabet.size());
            size_t idx=best-it;
            if(idx && idx!=prev){line+=alphabet[idx];count++;conf+=*best;}
            prev=idx;
        }
        if(count && conf/count>.45){if(!out.empty())out+=" ";out+=line;}
    }
    cout<<out<<endl;
    api->ReleaseSession(rec);api->ReleaseMemoryInfo(mem);api->ReleaseSessionOptions(opts);api->ReleaseEnv(env);
    return 0;
} catch(...) {return 8;}
