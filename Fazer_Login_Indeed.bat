@echo off
chcp 65001 >nul
title JobHunter AI - Login Indeed
color 0B
cls
echo ===============================================================
echo            JOBHUNTER AI - LOGIN INTERATIVO DO INDEED
echo ===============================================================
echo.
echo Abrindo a janela do navegador Chromium diretamente na sua tela...
echo.
cd /d "%~dp0"
dotnet run --no-build -- --login-indeed
echo.
echo Processo concluido.
pause

