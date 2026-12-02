@echo off
chcp 65001 > nul
echo ========================================================
echo       BUILD ỨNG DỤNG ĐỌC MARKDOWN (MD READER)
echo ========================================================
echo.
echo Chọn kiểu build bạn muốn:
echo  1. Bản nhẹ (Yêu cầu máy có cài .NET Runtime, dung lượng ~1.5 MB)
echo  2. Bản độc lập Self-contained (Chạy trên MỌI máy Windows 64-bit không cần cài .NET, ~70 MB)
echo.
set /p choice="Nhập lựa chọn (1 hoặc 2) rồi bấm Enter: "

if "%choice%"=="1" (
    echo.
    echo Đang build bản nhẹ (Framework-dependent)...
    dotnet publish MdReaderApp\MdReaderApp.csproj -c Release -r win-x64 --self-contained false -o "dist\MdReaderApp_Light"
    echo.
    echo [THÀNH CÔNG] File exe nằm tại: dist\MdReaderApp_Light\MdReaderApp.exe
) else (
    echo.
    echo Đang build bản độc lập (Self-contained)...
    dotnet publish MdReaderApp\MdReaderApp.csproj -c Release -r win-x64 --self-contained true -p:PublishTrimmed=false -o "dist\MdReaderApp_Standalone"
    echo.
    echo [THÀNH CÔNG] File exe nằm tại: dist\MdReaderApp_Standalone\MdReaderApp.exe
)

echo.
pause
