# Política de segurança

## Comunicar uma vulnerabilidade

Não publiques detalhes de vulnerabilidades exploráveis numa issue pública.

Contacta primeiro a equipa através do [Discord oficial](https://discord.gg/STtX2ygD8C) e indica que pretendes comunicar uma vulnerabilidade de forma privada. Inclui a versão afetada, o impacto observado, passos mínimos de reprodução e qualquer mitigação conhecida.

Nunca envies tokens, credenciais, endereços privados, configurações reais da VPS ou logs sem os rever e remover dados sensíveis.

## Âmbito

São especialmente relevantes falhas que permitam contornar a autenticação local entre agentes, executar ações de firewall sem autorização, expor o painel fora do modo configurado ou provocar bloqueios permanentes indevidos.

## Limite operacional

O SourceDump Sentinel é uma camada defensiva no host. Não garante disponibilidade contra ataques capazes de saturar a ligação antes de o tráfego alcançar o Windows.
