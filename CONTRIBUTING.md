# Contribuir para o SourceDump Sentinel

Contribuições técnicas, correções, traduções e melhorias de acessibilidade são bem-vindas.

## Fluxo recomendado

1. Cria um fork e uma branch dedicada.
2. Mantém cada alteração pequena e explicável.
3. Não introduzas telemetria externa, publicidade ou dependências remotas desnecessárias.
4. Executa `npm run build`, `npm run test:sites` e os builds .NET antes de abrir o pull request.
5. Explica o problema, a solução, o impacto e os testes realizados.

## Regras de segurança

- Nunca incluas credenciais, tokens, IPs privados, nomes reais de hosts ou configurações de produção.
- Alterações ao motor de bloqueio devem preservar allowlists, expiração automática e proteção da sessão administrativa.
- Funcionalidades simuladas devem estar claramente identificadas; o painel oficial não apresenta dados fictícios como telemetria real.

Ao contribuir, concordas que a tua contribuição seja distribuída segundo a Licença SourceDump.
