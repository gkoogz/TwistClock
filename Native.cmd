@echo off
call "%~1\VC\Auxiliary\Build\vcvars64.bat" >nul
if errorlevel 1 exit /b 1
cl /nologo /std:c++17 /EHsc /MT /O2 /LD /W3 /Fo:preview\Glass.obj Glass.cpp d3d11.lib d3dcompiler.lib /link /OUT:FoldGlass.dll /IMPLIB:preview\FoldGlass.lib
if errorlevel 1 exit /b 1
cl /nologo /EHsc /MT /O2 /Fo:preview\ShaderBuild.obj /Fe:preview\ShaderBuild.exe ShaderBuild.cpp d3dcompiler.lib
