part of 'administracao.dart';

const _gruposRestauracao = {
  'revisoes-confirmacao-email': 'Confirmação de e-mail',
  'revisoes-recuperacao-senha': 'Recuperação de senha',
  'revisoes-convites-vida': 'Convites de realidades',
  'revisoes-regras-vida': 'Regras de realidades',
  'revisoes-comprimento-senha': 'Comprimento de senha',
  'revisoes-historico-senha': 'Histórico de senhas',
  'revisoes-verificacao-senha': 'Verificação de senha',
  'revisoes-bloqueio-login': 'Bloqueio de login',
  'revisoes-duracao-sessao': 'Duração de sessão',
};

List<Widget> _botaoRestaurarParametro(
  BuildContext context,
  ParallelMeApi api,
  Set<String> codigos,
  String chave,
  String? parametro,
  Dados evento,
  VoidCallback atualizado,
) {
  if (!codigos.contains(_parametrosGestao) || evento['auditoriaId'] is! int) {
    return const [];
  }
  final grupo = _gruposRestauracao[chave];
  final individual = chave == 'parametro-historico' && parametro != null;
  if (grupo == null && !individual) return const [];
  if (individual && evento['valorAnterior'] is! int) return const [];
  if (!individual && evento['dadosAnteriores'] is! String) return const [];

  return [
    TextButton.icon(
      icon: const Icon(Icons.history_rounded),
      onPressed: () async {
        final restaurado = await Navigator.of(context).push<bool>(
          MaterialPageRoute(
            builder: (_) => _RestaurarParametroTela(
              api: api,
              titulo: grupo ?? 'Parâmetro do sistema',
              identificador: individual
                  ? parametro
                  : chave.substring('revisoes-'.length),
              individual: individual,
              evento: evento,
            ),
          ),
        );
        if (context.mounted && restaurado == true) atualizado();
      },
      label: const Text('Restaurar valores anteriores'),
    ),
  ];
}

class _RestaurarParametroTela extends StatefulWidget {
  const _RestaurarParametroTela({
    required this.api,
    required this.titulo,
    required this.identificador,
    required this.individual,
    required this.evento,
  });

  final ParallelMeApi api;
  final String titulo;
  final String identificador;
  final bool individual;
  final Dados evento;

  @override
  State<_RestaurarParametroTela> createState() =>
      _RestaurarParametroTelaState();
}

class _RestaurarParametroTelaState extends State<_RestaurarParametroTela> {
  final _form = GlobalKey<FormState>();
  final _motivo = TextEditingController();
  late var _dados = _carregar();
  bool _ocupado = false;
  String? _erro;

  String get _rotaParametro =>
      '$_sistema/parametros/${Uri.encodeComponent(widget.identificador)}';
  String get _rotaGrupo =>
      '$_sistema/configuracoes-operacionais/${Uri.encodeComponent(widget.identificador)}';

  Future<(List<Dados>, Dados)> _carregar() async {
    if (widget.individual) {
      final catalogo = await widget.api.listar('$_sistema/parametros');
      final atual = catalogo
          .where((p) => p['chave'] == widget.identificador)
          .firstOrNull;
      if (atual == null)
        throw const ApiFalha('Este parâmetro não está disponível.');
      return ([atual], {widget.identificador: widget.evento['valorAnterior']});
    }

    final dados = await widget.api.obter(_rotaGrupo);
    try {
      final antes = objeto(
        jsonDecode(widget.evento['dadosAnteriores'] as String),
      );
      return (lista(dados['parametros']), objeto(antes['valores']));
    } on FormatException {
      throw const ApiFalha('A revisão não contém valores restauráveis.');
    }
  }

  @override
  void dispose() {
    _motivo.dispose();
    super.dispose();
  }

  Future<void> _restaurar(List<Dados> atuais) async {
    if (_ocupado || !_form.currentState!.validate()) return;
    setState(() {
      _ocupado = true;
      _erro = null;
    });
    final id = widget.evento['auditoriaId'];
    final rota = widget.individual ? _rotaParametro : _rotaGrupo;
    try {
      await widget.api.gravar('POST', '$rota/historico/$id/restaurar', {
        'motivo': _motivo.text.trim(),
        if (widget.individual)
          'versaoRegistro': atuais.single['versaoRegistro']
        else
          'parametros': [
            for (final atual in atuais)
              {
                'chave': atual['chave'],
                'versaoRegistro': atual['versaoRegistro'],
              },
          ],
      });
      if (mounted) Navigator.pop(context, true);
    } on ApiFalha catch (erro) {
      if (mounted) {
        setState(
          () => _erro = erro.status == 409
              ? 'A configuração mudou. Recarregue a comparação antes de tentar de novo.'
              : erroVisivel(erro),
        );
      }
    } finally {
      if (mounted) setState(() => _ocupado = false);
    }
  }

  void _recarregar() => setState(() {
    _erro = null;
    _dados = _carregar();
  });

  @override
  Widget build(BuildContext context) => PopScope(
    canPop: !_ocupado,
    child: Scaffold(
      appBar: AppBar(
        title: Text(widget.titulo),
        actions: [
          IconButton(
            onPressed: _ocupado ? null : _recarregar,
            icon: const Icon(Icons.refresh_rounded),
            tooltip: 'Recarregar comparação',
          ),
        ],
      ),
      body: Leitura(
        futuro: _dados,
        recarregar: _recarregar,
        montar: (dados) {
          final (atuais, anteriores) = dados;
          final disponivel =
              atuais.isNotEmpty &&
              atuais.length == anteriores.length &&
              atuais.every(
                (p) =>
                    p['ativo'] == true &&
                    p['editavel'] == true &&
                    p['versaoRegistro'] is String &&
                    anteriores[p['chave']] is int,
              );
          final mudou = atuais.any((p) => p['valor'] != anteriores[p['chave']]);
          return Form(
            key: _form,
            child: ColunaCentral(
              largura: 760,
              children: [
                Text(
                  'Restaurar valores anteriores',
                  style: Theme.of(context).textTheme.titleLarge,
                ),
                const SizedBox(height: 12),
                Text('Revisão de origem · ${widget.evento['auditoriaId']}'),
                for (final p in atuais)
                  Card(
                    child: ListTile(
                      title: Text(p['nome'] as String? ?? p['chave'] as String),
                      subtitle: Text(
                        'Atual: ${p['valor'] ?? 'indisponível'}\nRestaurar: ${anteriores[p['chave']] ?? 'indisponível'}',
                      ),
                    ),
                  ),
                if (!disponivel)
                  const Aviso(
                    'Esta revisão não pode ser restaurada com os parâmetros atuais.',
                  )
                else if (!mudou)
                  const Aviso(
                    'Os valores atuais já correspondem a esta revisão.',
                  )
                else ...[
                  TextFormField(
                    controller: _motivo,
                    enabled: !_ocupado,
                    maxLength: 500,
                    minLines: 2,
                    maxLines: 4,
                    validator: obrigatorio,
                    decoration: const InputDecoration(
                      labelText: 'Motivo da restauração',
                    ),
                  ),
                  if (_erro case final String erro) Aviso(erro, erro: true),
                  AcaoPrincipal(
                    'Confirmar restauração',
                    ocupado: _ocupado,
                    acao: () => _restaurar(atuais),
                  ),
                ],
              ],
            ),
          );
        },
      ),
    ),
  );
}
