part of 'multiverso.dart';

enum _AcaoRapida {
  historia(
    'Registrar história',
    'Escolha onde registrar a história',
    Icons.auto_stories_outlined,
  ),
  memoria(
    'Guardar memória',
    'Escolha onde guardar a memória',
    Icons.bookmark_outline,
  ),
  conversa(
    'Iniciar conversa',
    'Escolha com quem conversar',
    Icons.forum_outlined,
  );

  const _AcaoRapida(this.titulo, this.selecao, this.icone);
  final String titulo;
  final String selecao;
  final IconData icone;
}

bool _podeEditarEmAcaoRapida(Dados vida) =>
    vida['statusVida'] == 1 &&
    (vida['souProprietario'] == true ||
        vida['meuPapel'] == 1 ||
        vida['meuPapel'] == 2);

class _AcoesRapidasTela extends StatelessWidget {
  const _AcoesRapidasTela({
    required this.api,
    required this.usuarioId,
    required this.vidas,
  });

  final ParallelMeApi api;
  final String usuarioId;
  final List<Dados> vidas;

  @override
  Widget build(BuildContext context) => Scaffold(
    appBar: AppBar(title: const Text('Criar e registrar')),
    body: ColunaCentral(
      largura: 700,
      children: [
        if (vidas.any(_podeEditarEmAcaoRapida))
          for (final acao in _AcaoRapida.values)
            Card(
              child: ListTile(
                leading: Icon(acao.icone, color: ciano),
                title: Text(acao.titulo),
                trailing: const Icon(Icons.chevron_right_rounded),
                onTap: () => Navigator.of(context).push<void>(
                  MaterialPageRoute(
                    builder: (_) => _RealidadeDaAcaoTela(
                      api: api,
                      usuarioId: usuarioId,
                      vidas: vidas,
                      acao: acao,
                    ),
                  ),
                ),
              ),
            ),
        Card(
          child: ListTile(
            leading: const Icon(Icons.flag_outlined, color: ciano),
            title: const Text('Planejar missão real'),
            trailing: const Icon(Icons.chevron_right_rounded),
            onTap: () => criarOuAbrirMissao(context, api),
          ),
        ),
      ],
    ),
  );
}

class _RealidadeDaAcaoTela extends StatefulWidget {
  const _RealidadeDaAcaoTela({
    required this.api,
    required this.usuarioId,
    required this.vidas,
    required this.acao,
  });

  final ParallelMeApi api;
  final String usuarioId;
  final List<Dados> vidas;
  final _AcaoRapida acao;

  @override
  State<_RealidadeDaAcaoTela> createState() => _RealidadeDaAcaoTelaState();
}

class _RealidadeDaAcaoTelaState extends State<_RealidadeDaAcaoTela> {
  String? _abrindo;
  String? _erro;

  Future<void> _abrir(Dados selecionada) async {
    if (_abrindo != null) return;
    final id = selecionada['vidaId'] as String;
    final rota = 'api/vidas/${Uri.encodeComponent(id)}';
    setState(() {
      _abrindo = id;
      _erro = null;
    });
    try {
      final inicio = await widget.api.obter('$rota/inicio');
      if (!mounted) return;
      final vida = objeto(inicio['vida']);
      if (!_podeEditarEmAcaoRapida(vida)) {
        setState(
          () => _erro = 'Esta realidade não permite novas gravações com seu acesso atual.',
        );
        return;
      }
      if (widget.acao == _AcaoRapida.conversa) {
        await Navigator.of(context).push<void>(
          MaterialPageRoute(
            builder: (_) => PrepararConversaTela(
              api: widget.api,
              vidaId: id,
              vidaNome: vida['nome'] as String,
              usuarioId: widget.usuarioId,
            ),
          ),
        );
        return;
      }
      final tipo = widget.acao == _AcaoRapida.historia
          ? TipoRegistro.historia
          : TipoRegistro.memoria;
      final gravou = await abrirNovoRegistro(
        context,
        api: widget.api,
        tipo: tipo,
        rota: '$rota/${tipo.rota}',
        categorias: lista(inicio[tipo.categoriasIniciais] ?? []),
        usuarioId: widget.usuarioId,
      );
      if (gravou == true && mounted) Navigator.of(context).pop();
    } catch (erro) {
      if (mounted) setState(() => _erro = erroVisivel(erro));
    } finally {
      if (mounted) setState(() => _abrindo = null);
    }
  }

  @override
  Widget build(BuildContext context) {
    final vidas = widget.vidas.where(_podeEditarEmAcaoRapida).toList();
    return Scaffold(
      appBar: AppBar(title: Text(widget.acao.selecao)),
      body: ColunaCentral(
        largura: 700,
        children: [
          if (_erro case final String erro) Aviso(erro, erro: true),
          if (vidas.isEmpty)
            const Aviso('Nenhuma realidade ativa com acesso de edição.'),
          for (final vida in vidas)
            Card(
              child: ListTile(
                leading: Icon(iconeVida(vida['icone']), color: ciano),
                title: Text(vida['nome'] as String),
                subtitle: Text(
                  vida['souProprietario'] == true
                      ? 'Minha realidade'
                      : 'Realidade compartilhada',
                ),
                trailing: _abrindo == vida['vidaId']
                    ? const SizedBox(
                        width: 20,
                        height: 20,
                        child: CircularProgressIndicator(strokeWidth: 2),
                      )
                    : const Icon(Icons.chevron_right_rounded),
                onTap: _abrindo == null ? () => _abrir(vida) : null,
              ),
            ),
        ],
      ),
    );
  }
}
