# Quickstart: validar o Módulo 4 de ponta a ponta

## Pré-requisitos

- Windows 10/11 com .NET 8 SDK e Visual Studio (ou `dotnet` CLI); Python 3.11+ para simuladores.
- Máquinas com NTP ativo (para medir latência fim a fim).
- Portas livres: 5400 (Módulo 4) e 5300 (mock do Módulo 3).

## Passos

1. Compilar: `dotnet build src/Filtros.App` (detalhes em `docs/TR-04`).
2. Subir o mock do Módulo 3: `python tests/integracao/mock_modulo3.py --porta 5300`.
3. Executar o Módulo 4 e conferir o estado "Escutando 5400".
4. Cadastrar a condição `ia > 15 && idMU == 3` na interface; confirmar `idCondicao = 1` e tipos
   `99/1, 99/2`.
5. Enviar carga: `python tests/integracao/sim_emissores.py --mus 10 --chaves 10 --evento --taxa-ms 1`
   (o simulador abre uma conexão por MU, uma por chave do Módulo 6, uma do Módulo 2 e uma do
   Módulo 3 com o `102/10` manual).
6. Observar no mock do Módulo 3 os pacotes `104/1` e `1/1` e, na interface, os contadores.

## Resultados esperados

- `104/1` com os campos do contrato, `seq` crescente, no máximo um por 100 ms por condição e MU.
- Contadores: soma por IED igual ao total de ocorrências.
- Derrubar o mock do Módulo 3: estado "Desconectado"; reconexão em até 500 ms após voltar.
- Parar um simulador: emissor "Perdido" em até 3,5 s.
- Reenviar um `102/10` com o mesmo `idComando`: contado uma vez; `duplicados` aumenta.

Contratos e modelo de dados: `contracts/` e `data-model.md`.
