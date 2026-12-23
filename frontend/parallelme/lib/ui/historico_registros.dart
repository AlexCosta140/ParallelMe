part of 'registros_vida.dart';

class _HistoricoRegistro extends StatelessWidget {
  const _HistoricoRegistro({
    required this.api,
    required this.rota,
    required this.tipo,
    required this.edita,
    required this.usuarioId,
    required this.categorias,
  });
  final ParallelMeApi api;
  final String rota;
  final TipoRegistro tipo;
  final bool edita;
  final String usuarioId;
  final List<Dados> categorias;

  @override
  Widget build(BuildContext context) => Scaffold(
    appBar: AppBar(title: const Text('Histórico de versões')),
    body: ListaPaginada(
      api: api,
      rota: '$rota/historico',
      tamanhoPagina: 20,
      vazia: 'Nenhuma versão registrada.',
      montar: (versoes) => Column(
        children: [
          for (final item in versoes)
            Card(
              child: ListTile(
                leading: const Icon(Icons.history_rounded, color: ciano),
                title: Text("Versão ${item['versao']} · ${item['titulo']}"),
                subtitle: Text(
                  horarioFormatado(context, item['dataRegistro'] as String),
                ),
                trailing: const Icon(Icons.chevron_right_rounded),
                onTap: () async {
                  final restaurou = await Navigator.of(context).push<bool>(
                    MaterialPageRoute(
                      builder: (_) => _CompararRegistro(
                        historico: this,
                        versao: item['versao'] as int,
                      ),
                    ),
                  );
                  if (context.mounted && restaurou == true)
                    Navigator.of(context).pop(true);
                },
              ),
            ),
        ],
      ),
    ),
  );
}

class _CompararRegistro extends StatefulWidget {
  const _CompararRegistro({required this.historico, required this.versao});
  final _HistoricoRegistro historico;
  final int versao;

  @override
  State<_CompararRegistro> createState() => _CompararRegistroState();
}

class _CompararRegistroState extends State<_CompararRegistro> {
  late Future<Dados> _dados = _carregar();
  bool _ocupado = false;
  String? _erro;

  String get _rota => '${widget.historico.rota}/historico/${widget.versao}';

  Future<Dados> _carregar() => widget.historico.api.obter('$_rota/comparacao');

  Future<void> _restaurar(Dados atual, Dados anterior) async {
    if (_ocupado ||
        !await revisarAcao(
          context,
          titulo: 'Restaurar a versão ${widget.versao}',
          item: anterior['titulo'] as String,
          efeito: 'A restauração grava uma nova versão. '
              'Se qualquer uma das duas versões for privada, o resultado permanece privado.',
          confirmar: 'Restaurar versão',
          icone: Icons.restore_rounded,
          dados: [
            ('Versão escolhida', '${widget.versao}'),
            ('Título atual', atual['titulo'] as String),
            ('Visibilidade resultante',
              anterior['visibilidade'] == 2 || atual['visibilidade'] == 2
                  ? 'Privada'
                  : 'Compartilhada'),
            if (anterior['dataRegistro'] case final String data)
              ('Versão registrada em', horarioFormatado(context, data)),
          ],
        ) ||
        !mounted ||
        _ocupado)
      return;

    setState(() {
      _ocupado = true;
      _erro = null;
    });
    try {
      await widget.historico.api.gravar('POST', '$_rota/restauracao', {
        'versaoRegistro': atual['versaoRegistro'],
      });
      if (mounted) {
        ScaffoldMessenger.of(
          context,
        ).showSnackBar(const SnackBar(content: Text('Versão restaurada.')));
        Navigator.of(context).pop(true);
      }
    } catch (erro) {
      if (mounted)
        setState(() {
          if (erro is ApiFalha && erro.status == 409) {
            _dados = _carregar();
            _erro =
                'A restauração encontrou um conflito. Revise a comparação atualizada.';
          } else {
            _erro = erroVisivel(erro);
          }
        });
    } finally {
      if (mounted) setState(() => _ocupado = false);
    }
  }

  @override
  Widget build(BuildContext context) => PopScope(
    canPop: !_ocupado,
    child: Scaffold(
      appBar: AppBar(title: const Text('Comparar versões')),
      body: Leitura(
        futuro: _dados,
        recarregar: () => setState(() => _dados = _carregar()),
        montar: (dados) {
          final anterior = objeto(dados['anterior']);
          final atual = objeto(dados['atual']);
          final projeto = widget.historico;
          final campos = <String, String>{
            'titulo': 'Título',
            'conteudo': 'Conteúdo',
            'categoriaHistoriaId': 'Categoria',
            'categoriaId': 'Categoria',
            'dataAcontecimento': 'Data do acontecimento',
            'importancia': 'Importância',
            'visibilidade': 'Visibilidade',
            'classificacao': 'Classificação',
          };
          final alterados = (dados['camposAlterados'] as List).cast<String>();
          final autor = atual['criadoPorUsuarioId'] == projeto.usuarioId;
          final mudaVisibilidade =
              anterior['visibilidade'] == 2 && atual['visibilidade'] != 2;
          final podeRestaurar =
              projeto.edita &&
              alterados.isNotEmpty &&
              (!mudaVisibilidade || autor);
          return ColunaCentral(
            largura: 860,
            children: [
              if (alterados.isEmpty)
                const Aviso(
                  'Esta versão tem os mesmos dados do registro atual.',
                )
              else
                Text(
                  'Alterações · ${alterados.map((campo) => campos[campo] ?? campo).join(', ')}',
                ),
              const SizedBox(height: 12),
              for (final (rotulo, item) in [
                ('Versão ${widget.versao}', anterior),
                ('Registro atual', atual),
              ]) ...[
                PainelCosmos(
                  child: Column(
                    crossAxisAlignment: CrossAxisAlignment.start,
                    children: [
                      Text(
                        rotulo,
                        style: Theme.of(context).textTheme.titleMedium,
                      ),
                      if (item['dataRegistro'] case final String data)
                        Text(horarioFormatado(context, data)),
                      const SizedBox(height: 8),
                      SelectableText(
                        item['titulo'] as String,
                        style: Theme.of(context).textTheme.headlineSmall,
                      ),
                      const SizedBox(height: 8),
                      Text(
                        item['visibilidade'] == 2 ? 'Privada' : 'Compartilhada',
                      ),
                      if (classificacoesNarrativas[item['classificacao']]
                          case final String classificacao)
                        Text(classificacao),
                      if (item['dataAcontecimento'] case final String dia)
                        Text(
                          'Data do acontecimento · ${_dataCurta(context, DateTime.parse(dia))}',
                        ),
                      if (item['importancia'] case final int importancia)
                        Text('Importância · $importancia'),
                      if (_categoria(item) case final String categoria)
                        Text('Categoria · $categoria'),
                      const Divider(),
                      SelectableText(item['conteudo'] as String),
                    ],
                  ),
                ),
                const SizedBox(height: 12),
              ],
              if (_erro != null) Aviso(_erro!, erro: true),
              if (_ocupado) const LinearProgressIndicator(),
              if (podeRestaurar)
                FilledButton.icon(
                  onPressed: _ocupado ? null : () => _restaurar(atual, anterior),
                  icon: const Icon(Icons.restore_rounded),
                  label: const Text('Restaurar esta versão'),
                ),
            ],
          );
        },
      ),
    ),
  );

  String? _categoria(Dados item) {
    final id = item[widget.historico.tipo.campoCategoria];
    if (id == null) return null;
    for (final categoria in widget.historico.categorias) {
      if (categoria['categoriaId'] == id ||
          categoria[widget.historico.tipo.campoCategoria] == id) {
        return categoria['nome'] as String?;
      }
    }
    return 'Categoria indisponível';
  }
}
