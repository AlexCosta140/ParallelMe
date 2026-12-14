part of 'comercial.dart';

class _DowngradePlano extends StatefulWidget {
  const _DowngradePlano({required this.api, required this.assinaturaId});
  final ParallelMeApi api;
  final String assinaturaId;

  @override
  State<_DowngradePlano> createState() => _DowngradePlanoState();
}

class _DowngradePlanoState extends State<_DowngradePlano> {
  String get _rotaMudancas =>
      '$_rota/assinaturas/${widget.assinaturaId}/mudancas';
  late Future<List<Dados>> _opcoes = _carregar();
  int _versao = 0;

  Future<List<Dados>> _carregar() => widget.api.listar('$_rotaMudancas/opcoes');

  void _atualizar() => setState(() {
    _opcoes = _carregar();
    _versao++;
  });

  Future<void> _abrir(String id, {required bool nova}) async {
    await Navigator.of(context).push<void>(
      MaterialPageRoute(
        builder: (_) => nova
            ? _ImpactoDowngrade(
                api: widget.api,
                rota: _rotaMudancas,
                planoId: id,
              )
            : _MudancaAgendada(api: widget.api, rota: '$_rotaMudancas/$id'),
      ),
    );
    if (mounted) _atualizar();
  }

  @override
  Widget build(BuildContext context) => DefaultTabController(
    length: 2,
    child: Scaffold(
      appBar: AppBar(
        title: const Text('Mudar para um plano menor'),
        actions: [
          IconButton(
            tooltip: 'Atualizar opções e histórico',
            onPressed: _atualizar,
            icon: const Icon(Icons.refresh_rounded),
          ),
        ],
        bottom: const TabBar(
          tabs: [
            Tab(text: 'Opções'),
            Tab(text: 'Histórico'),
          ],
        ),
      ),
      body: TabBarView(
        children: [
          Leitura(
            futuro: _opcoes,
            recarregar: _atualizar,
            montar: (opcoes) => ColunaCentral(
              largura: 780,
              children: [
                if (opcoes.isEmpty)
                  const Aviso(
                    'Nenhum plano menor disponível para esta assinatura.',
                  ),
                for (final opcao in opcoes)
                  Card(
                    child: ListTile(
                      leading: const Icon(
                        Icons.event_available_outlined,
                        color: ciano,
                      ),
                      title: Text(opcao['nome'] as String),
                      subtitle: Text(
                        "${valorComercial(context, opcao, 'valorMensal')} por mês",
                      ),
                      trailing: const Icon(Icons.chevron_right_rounded),
                      onTap: () =>
                          _abrir(opcao['planoId'] as String, nova: true),
                    ),
                  ),
              ],
            ),
          ),
          ListaPaginada(
            api: widget.api,
            rota: _rotaMudancas,
            versao: _versao,
            vazia: 'Nenhuma mudança registrada.',
            montar: (mudancas) => Column(
              children: [
                for (final mudanca in mudancas)
                  Card(
                    child: ListTile(
                      title: Text(_estado(mudanca['status'])),
                      subtitle: Text(
                        "Solicitada em ${_data(context, mudanca['solicitadoEm'])}",
                      ),
                      trailing: const Icon(Icons.chevron_right_rounded),
                      onTap: () => _abrir(mudanca['id'] as String, nova: false),
                    ),
                  ),
              ],
            ),
          ),
        ],
      ),
    ),
  );
}

class _ImpactoDowngrade extends StatefulWidget {
  const _ImpactoDowngrade({
    required this.api,
    required this.rota,
    required this.planoId,
  });
  final ParallelMeApi api;
  final String rota;
  final String planoId;

  @override
  State<_ImpactoDowngrade> createState() => _ImpactoDowngradeState();
}

class _ImpactoDowngradeState extends State<_ImpactoDowngrade> {
  final _id = novoUuid();
  late Future<Dados> _dados = _carregar();
  bool _ocupado = false;
  String? _erro;

  Future<Dados> _carregar() =>
      widget.api.obter('${widget.rota}/opcoes/${widget.planoId}/impacto');

  Future<void> _agendar(Dados opcao) async {
    if (_ocupado) return;
    setState(() {
      _ocupado = true;
      _erro = null;
    });
    try {
      final mudanca = objeto(
        await widget.api.gravar('POST', widget.rota, {
          'alteracaoId': _id,
          'planoDestinoId': widget.planoId,
        }),
      );
      if (!mounted) return;
      setState(() => _ocupado = false);
      Navigator.of(context).pushReplacement<void, void>(
        MaterialPageRoute(
          builder: (_) => _MudancaAgendada(
            api: widget.api,
            rota: "${widget.rota}/${mudanca['id']}",
            nomePlano: opcao['nome'] as String,
          ),
        ),
      );
    } catch (erro) {
      if (mounted)
        setState(() {
          _ocupado = false;
          _erro = erro is ApiFalha && erro.status == 409
              ? 'O agendamento está indisponível. Confira se já existe uma mudança ou um pagamento pendente.'
              : erroVisivel(erro);
        });
    }
  }

  @override
  Widget build(BuildContext context) => PopScope(
    canPop: !_ocupado,
    child: Scaffold(
      appBar: AppBar(title: const Text('Revisar mudança de plano')),
      body: Leitura(
        futuro: _dados,
        recarregar: () => setState(() => _dados = _carregar()),
        montar: (impacto) {
          final opcao = objeto(impacto['opcao']);
          return ColunaCentral(
            largura: 740,
            children: [
              PainelCosmos(
                child: Column(
                  crossAxisAlignment: CrossAxisAlignment.start,
                  children: [
                    Text(
                      opcao['nome'] as String,
                      style: Theme.of(context).textTheme.headlineSmall,
                    ),
                    _Campo(
                      'Nova mensalidade',
                      valorComercial(context, opcao, 'valorMensal'),
                    ),
                    _Campo(
                      'Mudança prevista para',
                      _data(context, opcao['aplicarEm']),
                    ),
                    _Campo(
                      'Cota base de armazenamento em bytes',
                      MaterialLocalizations.of(
                        context,
                      ).formatDecimal(opcao['cotaBaseBytes'] as int),
                    ),
                    const Divider(),
                    _Campo(
                      'Vidas incluídas no plano',
                      "${opcao['vidasIncluidas']}",
                    ),
                    _Campo('Vidas ativas', "${impacto['vidasAtivas']}"),
                    _Campo(
                      'Vagas adicionais no início do ciclo',
                      "${impacto['adicionaisNoInicio']}",
                    ),
                    if ((impacto['vidasExcedentes'] as int) > 0)
                      Aviso(
                        "Com o novo limite, ${impacto['vidasExcedentes']} vida(s) ativa(s) excederão as vagas disponíveis.",
                      ),
                    const SizedBox(height: 12),
                    FilledButton(
                      onPressed: _ocupado ? null : () => _agendar(opcao),
                      child: const Text('Confirmar agendamento'),
                    ),
                  ],
                ),
              ),
              if (_erro != null) Aviso(_erro!, erro: true),
            ],
          );
        },
      ),
    ),
  );
}

class _MudancaAgendada extends StatefulWidget {
  const _MudancaAgendada({
    required this.api,
    required this.rota,
    this.nomePlano,
  });
  final ParallelMeApi api;
  final String rota;
  final String? nomePlano;

  @override
  State<_MudancaAgendada> createState() => _MudancaAgendadaState();
}

class _MudancaAgendadaState extends State<_MudancaAgendada> {
  late Future<Dados> _dados = widget.api.obter(widget.rota);
  bool _ocupado = false;
  String? _erro;

  void _atualizar() => setState(() {
    _dados = widget.api.obter(widget.rota);
    _erro = null;
  });

  Future<void> _cancelar() async {
    if (_ocupado) return;
    final confirmou = await showDialog<bool>(
      context: context,
      builder: (context) => AlertDialog(
        title: const Text('Cancelar a mudança agendada?'),
        actions: [
          TextButton(
            onPressed: () => Navigator.pop(context, false),
            child: const Text('Voltar'),
          ),
          FilledButton(
            onPressed: () => Navigator.pop(context, true),
            child: const Text('Cancelar mudança'),
          ),
        ],
      ),
    );
    if (!mounted || confirmou != true || _ocupado) return;
    setState(() => _ocupado = true);
    try {
      await widget.api.excluir(widget.rota);
      if (mounted) _atualizar();
    } catch (erro) {
      if (mounted) setState(() => _erro = erroVisivel(erro));
    } finally {
      if (mounted) setState(() => _ocupado = false);
    }
  }

  Future<void> _pagar() async {
    await Navigator.of(context).push<void>(
      MaterialPageRoute(
        builder: (_) => CheckoutComercialTela.downgrade(
          api: widget.api,
          rotaMudanca: widget.rota,
        ),
      ),
    );
    if (mounted) _atualizar();
  }

  @override
  Widget build(BuildContext context) => Scaffold(
    appBar: AppBar(title: const Text('Mudança de plano')),
    body: Leitura(
      futuro: _dados,
      recarregar: _atualizar,
      montar: (mudanca) {
        final agendada = mudanca['status'] == 'AGENDADA';
        final emitido = mudanca['checkoutEmitido'] == true;
        final inicio = DateTime.tryParse(mudanca['aplicarEm'] as String? ?? '');
        final chegouData = inicio != null && !inicio.isAfter(DateTime.now());
        return ColunaCentral(
          largura: 740,
          children: [
            PainelCosmos(
              child: Column(
                crossAxisAlignment: CrossAxisAlignment.start,
                children: [
                  Text(
                    widget.nomePlano ?? _estado(mudanca['status']),
                    style: Theme.of(context).textTheme.headlineSmall,
                  ),
                  if (widget.nomePlano != null)
                    _Campo('Situação', _estado(mudanca['status'])),
                  _Campo('Prevista para', _data(context, mudanca['aplicarEm'])),
                  _Campo(
                    'Solicitada em',
                    _data(context, mudanca['solicitadoEm']),
                  ),
                  if (mudanca['aplicadoEm'] != null)
                    _Campo(
                      'Aplicada em',
                      _data(context, mudanca['aplicadoEm']),
                    ),
                  if (mudanca['canceladoEm'] != null)
                    _Campo(
                      'Cancelada em',
                      _data(context, mudanca['canceladoEm']),
                    ),
                  if (agendada && emitido)
                    const Text(
                      'Já houve emissão de checkout para esta mudança.',
                    ),
                  const SizedBox(height: 12),
                  Wrap(
                    spacing: 8,
                    runSpacing: 8,
                    children: [
                      if (agendada && chegouData)
                        FilledButton(
                          onPressed: _ocupado ? null : _pagar,
                          child: const Text('Revisar pagamento simulado'),
                        ),
                      if (agendada && !emitido)
                        OutlinedButton(
                          onPressed: _ocupado ? null : _cancelar,
                          child: const Text('Cancelar agendamento'),
                        ),
                      IconButton(
                        tooltip: 'Atualizar mudança',
                        onPressed: _ocupado ? null : _atualizar,
                        icon: const Icon(Icons.refresh_rounded),
                      ),
                    ],
                  ),
                ],
              ),
            ),
            if (_erro != null) Aviso(_erro!, erro: true),
          ],
        );
      },
    ),
  );
}
