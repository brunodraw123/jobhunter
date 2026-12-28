#!/usr/bin/env bash
# =============================================================================
# JobHunter AI — Bootstrap de Homelab Ubuntu Server 24.04 LTS
# Configura automaticamente:
#   1. Tampa fechada sem suspender (HandleLidSwitch=ignore)
#   2. Swap de 2 GB (proteção extra de memória para notebooks de 4 GB RAM)
#   3. Docker Engine + Docker Compose plugin
#   4. Tailscale (VPN privada para acesso remoto pelo celular sem abrir portas)
#
# Uso no Ubuntu Server (após clonar o repositório):
#   chmod +x scripts/setup-homelab.sh
#   sudo ./scripts/setup-homelab.sh
# =============================================================================
set -euo pipefail

if [ "$EUID" -ne 0 ]; then
  echo "Execute com sudo: sudo ./scripts/setup-homelab.sh"
  exit 1
fi

TARGET_USER="${SUDO_USER:-$USER}"

echo "==> [1/5] Atualizando pacotes base do Ubuntu Server..."
apt-get update -y && apt-get install -y ca-certificates curl git ufw

echo "==> [2/5] Configurando notebook para NAO suspender ao fechar a tampa..."
sed -i 's/^#\?HandleLidSwitch=.*/HandleLidSwitch=ignore/' /etc/systemd/logind.conf
sed -i 's/^#\?HandleLidSwitchExternalPower=.*/HandleLidSwitchExternalPower=ignore/' /etc/systemd/logind.conf
sed -i 's/^#\?HandleLidSwitchDocked=.*/HandleLidSwitchDocked=ignore/' /etc/systemd/logind.conf
systemctl restart systemd-logind || true

echo "==> [3/5] Garantindo arquivo de Swap de 2 GB (folga para Chromium + SQL Server)..."
if ! swapon --show | grep -q '/swapfile'; then
  fallocate -l 2G /swapfile
  chmod 600 /swapfile
  mkswap /swapfile
  swapon /swapfile
  grep -q '/swapfile' /etc/fstab || echo '/swapfile none swap sw 0 0' >> /etc/fstab
  echo "    Swap de 2 GB criado e ativado."
else
  echo "    Swap ja configurado."
fi

echo "==> [4/5] Instalando Docker Engine + Docker Compose..."
if ! command -v docker >/dev/null 2>&1; then
  curl -fsSL https://get.docker.com | sh
  usermod -aG docker "$TARGET_USER"
  systemctl enable --now docker
else
  echo "    Docker ja instalado."
fi

echo "==> [5/5] Instalando Tailscale (VPN privada para acesso remoto seguro)..."
if ! command -v tailscale >/dev/null 2>&1; then
  curl -fsSL https://tailscale.com/install.sh | sh
  systemctl enable --now tailscaled
else
  echo "    Tailscale ja instalado."
fi

echo ""
echo "======================================================================"
echo " Setup do Homelab concluido!"
echo " Proximos passos manuais:"
echo "   1. Conecte o Tailscale:  sudo tailscale up"
echo "   2. Saia e entre no SSH novamente (para aplicar o grupo 'docker')."
echo "   3. Crie o .env:          cp .env.example .env && nano .env"
echo "   4. Copie do seu PC Windows para a pasta do projeto:"
echo "      - candidate_profile.json"
echo "      - linkedin_state.json"
echo "      - pasta CVs/"
echo "   5. Suba os containers:   docker compose up -d --build"
echo "======================================================================"
