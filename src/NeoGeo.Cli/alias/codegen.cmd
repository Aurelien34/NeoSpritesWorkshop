@echo off
rem Alias of the old codegen.exe: codegen <project> <output.s>
"%~dp0neosprites.exe" codegen %*
exit /b %ERRORLEVEL%
