part of 'registros_vida.dart';

class LixeiraRegistrosTela extends StatefulWidget {
  const LixeiraRegistrosTela({
    super.key,
    required this.api,
    required this.rotaVida,
  });
  final ParallelMeApi api;
  final String rotaVida;

  @override
  State<LixeiraRegistrosTela> createState() => _LixeiraRegistrosState();
}

class _LixeiraRegistrosState extends State<LixeiraRegistrosTela> {
  late Future<Dados> _dados = _carregar();
  Future<Dados> _carregar() =>
      widget.api.obter('${widget.rotaVida}/lixeira/conteudos/resumo');

  @override
  Widget build(BuildContext context) => Scaffold(
    appBar: AppBar(title: const Text('Lixeira de conteúdo')),
    body: Leitura(
      futuro: _dados,
      recarregar: () => setState(() => _dados = _carregar()),
      montar: (dados) => ColunaCentral(
        children: [
          for (final tipo in TipoRegistro.values)
            Card(
              child: ListTile(
                leading: Icon(tipo.icone, color: ciano),
                title: Text(tipo.plural),
                subtitle: Text("${dados[tipo.rota]} recuperáveis"),
                trailing: const Icon(Icons.chevron_right_rounded),
                onTap: () async {
                  await Navigator.of(context).push<void>(
                    MaterialPageRoute(
                      builder: (_) => _RegistrosExcluidos(
                        api: widget.api,
                        rota: '${widget.rotaVida}/${tipo.rota}/lixeira',
                        tipo: tipo,
                      ),
                    ),
                  );
                  if (mounted) setState(() => _dados = _carregar());
                },
              ),
            ),
        ],
      ),
    ),
  );
}

class _RegistrosExcluidos extends StatefulWidget {
  const _RegistrosExcluidos({
    required this.api,
    required this.rota,
    required this.tipo,
  });
  final ParallelMeApi api;
  final String rota;
  final TipoRegistro tipo;

  @override
  State<_RegistrosExcluidos> createState() => _RegistrosExcluidosState();
}

class _RegistrosExcluidosState extends State<_RegistrosExcluidos> {
  int _versao = 0;
  @override
  Widget build(BuildContext context) => Scaffold(
    appBar: AppBar(title: Text('Lixeira de ${widget.tipo.plural}')),
    body: ListaPaginada(
      api: widget.api,
      rota: widget.rota,
      versao: _versao,
      vazia: 'Nenhum registro recuperável.',
      montar: (itens) => Column(
        children: [
          for (final item in itens)
            Card(
              child: ListTile(
                title: Text(item['titulo'] as String),
                subtitle: Text(
                  "Recuperável até ${horarioFormatado(context, item['recuperavelAte'] as String)}",
                ),
                onTap: () async {
                  final mudou = await Navigator.of(context).push<bool>(
                    MaterialPageRoute(
                      builder: (_) => _RestaurarRegistro(
                        api: widget.api,
                        rota: "${widget.rota}/${item['conteudoId']}",
                      ),
                    ),
                  );
                  if (mounted && mudou == true) setState(() => _versao++);
                },
              ),
            ),
        ],
      ),
    ),
  );
}

class _RestaurarRegistro extends StatefulWidget {
  const _RestaurarRegistro({required this.api, required this.rota});
  final ParallelMeApi api;
  final String rota;

  @override
  State<_RestaurarRegistro> createState() => _RestaurarRegistroState();
}

class _RestaurarRegistroState extends State<_RestaurarRegistro> {
  late Future<Dados> _dados = widget.api.obter(widget.rota);
  bool _ocupado = false;
  String? _erro;
  Future<void> _restaurar(Dados item) async {
    if (_ocupado) return;
    final confirmou = await revisarAcao(
      context,
      titulo: 'Revisar recuperação do registro',
      item: item['titulo'] as String? ?? 'Registro na lixeira',
      efeito:
          'O registro voltará a aparecer na realidade para quem tiver acesso.',
      confirmar: 'Restaurar registro',
      icone: Icons.restore_from_trash_outlined,
    );
    if (!confirmou || !mounted || _ocupado) return;
    setState(() {
      _ocupado = true;
      _erro = null;
    });
    try {
      await widget.api.gravar('PUT', widget.rota, {
        'versaoRegistro': item['versaoRegistro'],
      });
      if (mounted) Navigator.of(context).pop(true);
    } catch (erro) {
      if (mounted) setState(() => _erro = erroVisivel(erro));
    } finally {
      if (mounted) setState(() => _ocupado = false);
    }
  }

  @override
  Widget build(BuildContext context) => PopScope(
    canPop: !_ocupado,
    child: Scaffold(
      appBar: AppBar(title: const Text('Registro na lixeira')),
      body: Leitura(
        futuro: _dados,
        recarregar: () =>
            setState(() => _dados = widget.api.obter(widget.rota)),
        montar: (item) => ColunaCentral(
          children: [
            Text(
              item['titulo'] as String,
              style: Theme.of(context).textTheme.headlineSmall,
            ),
            Text(
              "Excluído em ${horarioFormatado(context, item['dataExclusao'] as String)}",
            ),
            Text(
              "Recuperável até ${horarioFormatado(context, item['recuperavelAte'] as String)}",
            ),
            if (_erro != null) Aviso(_erro!, erro: true),
            FilledButton(
              onPressed: _ocupado ? null : () => _restaurar(item),
              child: const Text('Restaurar registro'),
            ),
          ],
        ),
      ),
    ),
  );
}
