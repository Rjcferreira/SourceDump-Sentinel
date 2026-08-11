<div align="center">
  <img src="docs/assets/banner.svg" alt="SourceDump Sentinel" width="100%">

  **Defesa adaptativa e observabilidade de rede para Windows**

  [![Windows](https://img.shields.io/badge/Windows-10%20%7C%2011%20%7C%20Server-00c8ff?style=for-the-badge&logo=windows)](#compatibilidade)
  [![.NET](https://img.shields.io/badge/.NET-8.0-7b61ff?style=for-the-badge&logo=dotnet)](#compilar)
  [![Release](https://img.shields.io/badge/release-v0.4.3-16e0a1?style=for-the-badge)](../../releases)
  [![Free](https://img.shields.io/badge/distribuição-gratuita-ffb020?style=for-the-badge)](LICENSE.md)
</div>

![Visão geral real do SourceDump Sentinel](docs/assets/dashboard-overview.png)

## O que é

O SourceDump Sentinel é uma ferramenta defensiva autónoma para Windows 10/11 e Windows Server. Observa as interfaces e ligações do próprio host, aprende uma linha de base, identifica picos de ligações e varrimentos de portas e aplica bloqueios temporários através da Windows Filtering Platform.

Não ocupa nem redireciona as portas das aplicações protegidas. O único serviço HTTP exposto pela aplicação é o painel, limitado por defeito a `localhost:8090`.

## Arquitetura de três agentes

- **Sentinel Sensor:** observa interfaces, serviços e novas ligações a cada 250 ms com privilégios reduzidos.
- **Sentinel Defense Engine:** processo SYSTEM isolado e único componente autorizado a gerir filtros WFP.
- **Sentinel Control:** serve o painel local e encaminha pedidos autenticados ao Engine.
- Canal interno em `127.0.0.1`, protegido por credenciais aleatórias de 256 bits geradas em cada instalação.
- Arranque persistente e recuperação independente dos três processos.

## Funcionalidades

- Telemetria real e gráficos oscilantes dos últimos 15 minutos.
- Inventário automático de interfaces e serviços escutados.
- Deteção adaptativa de picos de ligações e varrimentos de portas.
- Bloqueios temporários, remoção manual e expiração automática.
- Proteção automática da sessão RDP administrativa.
- Relatórios CSV, histórico auditável e alertas em tempo real.
- Painel responsivo em Português, Inglês, Francês e Alemão.
- Verificação de integridade da distribuição oficial.
- Interface offline honesta, sem estatísticas ou ameaças fictícias.

## Instalação rápida

1. Descarrega o ZIP mais recente em **Releases**.
2. Extrai todo o conteúdo para uma pasta nova.
3. Executa `Instalar.bat` como Administrador.
4. Aceita o UAC e aguarda a verificação dos três agentes.
5. O painel abre automaticamente no endereço local configurado.

Os executáveis `win-x64` são self-contained: a máquina de destino não precisa de Node.js nem do runtime .NET instalado.

Para atualizar uma instalação existente, extrai a nova versão numa pasta limpa e executa `Atualizar.bat` como Administrador.

Se o painel, os gráficos ou algum agente não funcionarem corretamente, executa `Recolher-Diagnostico.bat` como Administrador. O utilitário não altera a instalação: cria no Ambiente de Trabalho um ZIP com o estado dos três agentes, tarefas, serviços defensivos, portas, telemetria e excertos sanitizados dos logs. Tokens, nome da máquina, utilizador e endereços IPv4 são ocultados automaticamente; revê sempre o ZIP antes de o partilhares.

## Compatibilidade

- Windows 10 x64
- Windows 11 x64
- Windows Server 2019, 2022 e versões posteriores compatíveis com .NET 8
- Serviços Windows BFE e MpsSvc operacionais
- Privilégios de Administrador para instalação e gestão da firewall

## Segurança por defeito

- O sistema inicia em aprendizagem e nunca anuncia proteção antes das verificações.
- Loopback, endereços do host, privados e link-local não são candidatos automáticos a bloqueio.
- Todos os bloqueios automáticos expiram; o mínimo configurável é cinco minutos.
- Sensor e painel não possuem privilégios para alterar diretamente a firewall.
- Alterações aos identificadores oficiais da distribuição são registadas em `integrity.log`.

## Limitação importante

O Sentinel protege o host e reage ao tráfego que chega ao Windows. Não substitui mitigação upstream. Se um ataque volumétrico saturar a ligação da VPS antes de alcançar o sistema operativo, continua a ser necessária proteção anti-DDoS do fornecedor de alojamento.

## Compilar

Em Windows 10/11 ou Windows Server x64, o script de release verifica automaticamente o SDK .NET 8 e o Node.js. Se estiverem ausentes, instala cópias locais em `%LOCALAPPDATA%\SDDeps`, sem alterar o PATH global nem exigir reinício. A primeira compilação necessita de acesso à Internet para descarregar as dependências oficiais.

```powershell
powershell -ExecutionPolicy Bypass -File .\build-release.ps1
```

O ZIP produzido continua a ser `win-x64` e self-contained; as máquinas onde a release é instalada não precisam de .NET nem de Node.js.

## Contribuir

Melhorias reais são bem-vindas. Consulta [CONTRIBUTING.md](CONTRIBUTING.md) antes de abrir um pull request. Vulnerabilidades devem seguir [SECURITY.md](SECURITY.md).

## Licença e comunidade

Distribuição gratuita obrigatória segundo a [Licença SourceDump](LICENSE.md). Versões derivadas podem identificar a autoria das suas melhorias, mas não podem vender cópias do projeto nem apagar a origem do trabalho base.

- [PayPal — apoiar voluntariamente o projeto](https://www.paypal.com/paypalme/rjota)
- [Discord — comunidade e suporte](https://discord.gg/STtX2ygD8C)

Copyright © 2026 SourceDump Store.
