@echo off
setlocal
call "%QIK_VC%" >nul || exit /b 1
cmake -S "%QIK_JPEG%" -B .deps\jpeg-build -G "NMake Makefiles" -DCMAKE_BUILD_TYPE=Release -DWITH_CRT_DLL=OFF -DENABLE_SHARED=OFF -DWITH_SIMD=OFF -DWITH_TOOLS=OFF -DWITH_TESTS=OFF || exit /b 1
cmake --build .deps\jpeg-build --target turbojpeg-static || exit /b 1
cl /nologo /std:c++17 /W4 /O2 /EHsc /MT /LD /utf-8 /permissive- /guard:cf /DUNICODE /D_UNICODE /DNOMINMAX /I"%QIK_JPEG%\src" /I.deps\jpeg-build /Foobj\ native\*.cpp /link /guard:cf /CETCOMPAT /DELAYLOAD:d3d11.dll /DELAYLOAD:d2d1.dll /OUT:bin\ImageCore.dll /IMPLIB:obj\ImageCore.lib .deps\jpeg-build\turbojpeg-static.lib windowscodecs.lib ole32.lib advapi32.lib shell32.lib uuid.lib
exit /b %errorlevel%
