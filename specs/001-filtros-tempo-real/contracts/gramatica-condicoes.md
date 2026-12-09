# Gramática das condições (v1.0)

```text
condicao := termo ( "&&" termo )*
termo    := campo operador literal
operador := ">" | "<" | ">=" | "<=" | "==" | "!="
campo    := identificador do catálogo de campos (contracts/pacotes-recebidos.md)
literal  := numero | texto
numero   := ["-"] digitos ["." digitos]
texto    := '"' caracteres sem aspas '"'
```

Espaços entre símbolos são livres. Limites: até 8 termos e 200 caracteres.

## Regras semânticas

1. O campo deve existir no catálogo; caso contrário, erro `CAMPO_DESCONHECIDO` na posição do campo.
2. Campo numérico exige literal numérico (qualquer operador); campo texto exige literal texto e
   operador `==` ou `!=` (`TIPO_INCOMPATIVEL`).
3. Para campos enumerados, o literal deve pertencer à enumeração de pelo menos um tipo que contém
   o campo (`VALOR_FORA_DA_ENUMERACAO`). A enumeração depende do tipo: `modo` vale `NORMAL` ou
   `EVENTO` no `99/x` e `NORMAL` ou `MANUTENCAO` no `102/1` e no `102/11`.
4. Tipos inferidos = interseção dos tipos que contêm cada campo citado. Campos do cabeçalho
   (`tipo`, `versao`, `modulo`, `idOrigem`, `seq`, `ts`) existem em todos os tipos. Um termo
   `tipo == "99/2"` também restringe os tipos inferidos a `99/2`. Um termo `==` sobre campo
   enumerado restringe aos tipos cuja enumeração contém o literal (ex.: `modo == "MANUTENCAO"`
   só ocorre no `102/1` e no `102/11`).
5. Interseção vazia: `CONDICAO_INATINGIVEL`. Tipos declarados fora dos inferidos:
   `TIPOS_CONTRADITORIOS`.
6. Em tempo de execução: campo opcional ausente no pacote => termo falso (o pacote sem campo
   obrigatório já foi descartado no receptor); tipo inesperado do valor =>
   termo falso e contador `anomaliasTipoCampo`; `==` entre números usa tolerância de 1e-6.
7. Forma canônica (`descricao` do `104/1`): termos separados por ` && `, um espaço em torno de
   cada operador, texto sempre entre aspas duplas.

## Exemplos

| Texto | Resultado |
|---|---|
| `ia > 15 && idMU == 3` | válida; tipos inferidos `99/1`, `99/2` |
| `estado == "ABERTA"` | válida; tipos inferidos `102/1`, `102/11` |
| `ia > 15 && estado == "ABERTA"` | `CONDICAO_INATINGIVEL` |
| `ia > "15"` | `TIPO_INCOMPATIVEL` |
| `xyz > 3` | `CAMPO_DESCONHECIDO` |
| `modo == "MANUTENCAO"` | válida; tipos inferidos `102/1`, `102/11` |
| `modo == "MANUTENCAO" && ia > 15` | `CONDICAO_INATINGIVEL` |
| `origemComando == "OPERADOR"` | válida; tipo inferido `102/10` |
| `modo == "ALERTA"` | `VALOR_FORA_DA_ENUMERACAO` |
| `ia > 15 \|\| ib > 15` | erro de sintaxe na v1.0 (disjunção prevista para v1.1) |
