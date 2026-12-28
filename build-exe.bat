@echo off
cd /d "%~dp0"
dotnet publish AxiomOptimizer.csproj -c Release -o exe
if errorlevel 1 (echo Build failed. Copy the errors above.) else (echo Done: exe\AxiomOptimizer.exe)
pause
