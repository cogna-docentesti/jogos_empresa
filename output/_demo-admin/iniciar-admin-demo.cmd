@echo off
cd /d "%~dp0"
where node > node-path.txt 2>&1
node --version >> node-path.txt 2>&1
echo Admin de demonstracao em http://localhost:3100 (feche esta janela para parar)
node iniciar-admin-demo.mjs > admin-demo.log 2>&1
