# Atualização do SQL Server do ParallelMe após o script 042

Pacote extraído da versão do ParallelMe que inclui o PR #218, commit `083fc41`.
Contém 82 migrações numeradas. Os scripts publicados nessa versão vão de 043 a 121 e incluem 124, 125 e 126. Os números 122 e 123 não têm arquivos nessa versão.

## Executar no SQL Server Management Studio

1. Extraia o ZIP e faça um backup do `ParallelMe_Dev`. Se puder, use primeiro uma cópia chamada `ParallelMe_Test`. Pare a API durante a atualização.
2. Conecte-se à instância do SQL Server e selecione `ParallelMe_Dev` ou `ParallelMe_Test`. Use uma conta com permissão para atualizar o esquema.
3. Abra `Atualizar_ParallelMe_043_a_126.sql`. No SSMS, ative **Consulta → Modo SQLCMD** e execute o arquivo inteiro. O lote é autocontido e informa o arquivo em execução. Ele para no primeiro erro e termina com o diagnóstico de esquema.
4. Se parar, anote o nome da migração e a primeira mensagem de erro. Cada migração tem seu próprio comportamento transacional. As migrações anteriores já concluídas podem ter sido confirmadas. Resolva o erro antes de continuar pelos scripts individuais em `database/`, na ordem numérica.
5. Depois de concluir, execute `Verificar_Esquema_Para_Flutter.sql` usando a conta da API. O diagnóstico lista objetos ou colunas ausentes ou sem visibilidade para a conta. Confira também `/health/ready` ao reiniciar a API.

## O que o pacote contém

- `database/` contém os scripts originais usados pelo lote. As verificações existentes incluem `OBJECT_ID`, `COL_LENGTH` e catálogos do SQL Server. Algumas migrações também alteram definições de views, funções, índices, restrições ou dados de configuração. As verificações não equivalem a uma garantia de reaplicação em qualquer esquema parcial ou alterado manualmente.
- `opcional/124_Remover_Procedures_Substituidas_Pela_API.sql` remove procedures legadas que existirem. Execute esse arquivo separadamente apenas após implantar a API substituta e confirmar que nenhuma versão antiga ainda depende das procedures.
- O script 125 cria o vínculo entre a realidade derivada e a alternativa original. O 126 cria `ia.AnexosMensagem`, que vincula mensagens aos anexos privados do chat.
- `Inventario_SHA256.tsv` identifica as cópias dos scripts originais.

O lote pressupõe a base instalada até o 042. A checagem inicial cobre pré-requisitos conhecidos e não substitui o diagnóstico nem a execução em uma cópia do banco. Este pacote foi conferido contra o repositório, sem execução no seu SQL Server.
