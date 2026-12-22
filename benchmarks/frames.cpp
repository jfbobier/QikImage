#include <png.h>
#include <cstdio>
#include <cstdlib>
#include <vector>
#include <cstdint>
#include <cstring>
int main(int argc,char** argv){
    if(argc!=2)return 1;
    int n=atoi(argv[1]),w=4032,h=3024;
    png_image img{};img.version=PNG_IMAGE_VERSION;
    if (!png_image_begin_read_from_file(&img,"seed.png"))return 1;
    img.format=PNG_FORMAT_RGB;
    std::vector<unsigned char> input(PNG_IMAGE_SIZE(img)),output(w*h*3);
    if(!png_image_finish_read(&img,nullptr,input.data(),0,nullptr))return 2;
    for(int y=0;y<h;y++)for(int x=0;x<w;x++){
        auto p=&output[(y*w+x)*3];
        int u=(x+n*97)%(2*img.width),v=(y+n*53)%(2*img.height);
        if(u>=int(img.width))u=2*img.width-u-1;
        if(v>=int(img.height))v=2*img.height-v-1;
        memcpy(p,&input[(v*img.width+u)*3],3);
        if(abs(x-w/2)<340 && abs(y-h/2)<340){
            for(int c=0;c<3;c++)p[c]=(1+n%6)&(1<<c)?227:27;
        }
    }
    png_image png{};png.version=PNG_IMAGE_VERSION;png.width=w;png.height=h;png.format=PNG_FORMAT_RGB;
    png.flags=PNG_IMAGE_FLAG_FAST;
    return !png_image_write_to_file(&png,"frame.png",0,output.data(),0,nullptr);
}
