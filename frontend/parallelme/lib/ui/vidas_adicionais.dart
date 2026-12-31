part of 'comercial.dart';

const _rotaVidasAdicionais = '$_rota/vidas-adicionais';

class _VidasAdicionais extends StatefulWidget {
  const _VidasAdicionais({required this.api});
  final ParallelMeApi api;

  @override
  State<_VidasAdicionais> createState() => _VidasAdicionaisState();
}

class _VidasAdicionaisState extends State<_VidasAdicionais> {
  int _versao = 0;

  void _atualizar() => setState(() => _versao++);

  @override
  Widget build(BuildContext context) => DefaultTabController(
    length: 3,
    child: Scaffold(
      appBar: AppBar(
        title: const Text('Vidas adicionais'),
        actions: [
          IconButton(
            tooltip: 'Atualizar compras',
            onPressed: _atualizar,
            icon: const Icon(Icons.refresh_rounded),
          ),
        ],
        bottom: const TabBar(
          tabs: [
            Tab(text: 'Cotação'),
            Tab(text: 'Vigentes'),
            Tab(text: 'Histórico'),
          ],
        ),
      ),
      body: TabBarView(
        children: [
          _CotacaoVagas(api: widget.api, aoVoltar: _atualizar),
          _ComprasVagas(api: widget.api, versao: _versao, vigentes: true),
          _ComprasVagas(api: widget.api, versao: _versao, vigentes: false),
        ],
      ),
    ),
  );
}

class _CotacaoVagas extends StatefulWidget {
  const _CotacaoVagas({required this.api, required this.aoVoltar});
  final ParallelMeApi api;
  final VoidCallback aoVoltar;

  @override
  State<_CotacaoVagas> createState() => _CotacaoVagasState();
}

class _CotacaoVagasState extends State<_CotacaoVagas> {
  final _form = GlobalKey<FormState>();
  final _vagas = TextEditingController(text: '1');
  Future<Dados?>? _cotacao;

  @override
  void dispose() {
    _vagas.dispose();
    super.dispose();
  }

  Future<Dados?> _carregar(int vagas) async {
    try {
      return await widget.api.obter(
        '$_rotaVidasAdicionais/cotacao?vagas=$vagas',
      );
    } on ApiFalha catch (erro) {
      if (erro.status == 404) return null;
      rethrow;
    }
  }

  void _cotar() {
    if (!_form.currentState!.validate()) return;
    setState(() => _cotacao = _carregar(int.parse(_vagas.text.trim())));
  }

  Future<void> _revisar(Dados cotacao) async {
    await Navigator.of(context).push<void>(
      MaterialPageRoute(
        builder: (_) => CheckoutComercialTela.vidas(
          api: widget.api,
          vagas: cotacao['vagas'] as int,
          valor: cotacao['valor'] as num,
          preco: valorComercial(context, cotacao, 'valor'),
        ),
      ),
    );
    if (mounted) {
      setState(() => _cotacao = null);
      widget.aoVoltar();
    }
  }

  @override
  Widget build(BuildContext context) => ColunaCentral(
    largura: 740,
    children: [
      PainelCosmos(
        child: Form(
          key: _form,
          child: Column(
            crossAxisAlignment: CrossAxisAlignment.start,
            children: [
              Text(
                'Vagas para o ciclo atual',
                style: Theme.of(context).textTheme.headlineSmall,
              ),
              const SizedBox(height: 12),
              TextFormField(
                controller: _vagas,
                keyboardType: TextInputType.number,
                decoration: const InputDecoration(
                  labelText: 'Quantidade de vagas',
                ),
                onChanged: (_) {
                  if (_cotacao != null) setState(() => _cotacao = null);
                },
                validator: (texto) {
                  final valor = int.tryParse(texto?.trim() ?? '');
                  return valor == null || valor < 1 || valor > 20
                      ? 'Informe de 1 a 20 vagas.'
                      : null;
                },
              ),
              const SizedBox(height: 12),
              OutlinedButton(
                onPressed: _cotar,
                child: const Text('Calcular valor proporcional'),
              ),
            ],
          ),
        ),
      ),
      if (_cotacao != null) ...[
        const SizedBox(height: 12),
        FutureBuilder<Dados?>(
          future: _cotacao,
          builder: (context, estado) {
            if (estado.connectionState != ConnectionState.done)
              return const LinearProgressIndicator();
            if (estado.hasError)
              return Aviso(erroVisivel(estado.error), erro: true);
            final cotacao = estado.data;
            if (cotacao == null)
              return const Aviso(
                'A compra de vagas está indisponível para esta conta no momento.',
              );
            return PainelCosmos(
              child: Column(
                crossAxisAlignment: CrossAxisAlignment.start,
                children: [
                  _Campo('Vagas', "${cotacao['vagas']}"),
                  _Campo(
                    'Mensalidade por vaga',
                    valorComercial(context, cotacao, 'valorMensalPorVaga'),
                  ),
                  _Campo(
                    'Valor proporcional',
                    valorComercial(context, cotacao, 'valor'),
                  ),
                  _Campo(
                    'Vagas válidas até',
                    _data(context, cotacao['validaAte']),
                  ),
                  const SizedBox(height: 12),
                  FilledButton(
                    onPressed: () => _revisar(cotacao),
                    child: const Text('Revisar pagamento simulado'),
                  ),
                ],
              ),
            );
          },
        ),
      ],
    ],
  );
}

class _ComprasVagas extends StatelessWidget {
  const _ComprasVagas({
    required this.api,
    required this.versao,
    required this.vigentes,
  });
  final ParallelMeApi api;
  final int versao;
  final bool vigentes;

  @override
  Widget build(BuildContext context) => ListaPaginada(
    api: api,
    rota: vigentes
        ? '$_rotaVidasAdicionais/compras/vigentes'
        : '$_rotaVidasAdicionais/compras',
    versao: versao,
    vazia: vigentes
        ? 'Nenhuma compra vigente.'
        : 'Nenhuma compra de vagas registrada.',
    montar: (compras) => Column(
      children: [
        for (final compra in compras)
          Card(
            child: ListTile(
              title: Text(
                compra['vagas'] == 1 ? '1 vaga' : "${compra['vagas']} vagas",
              ),
              subtitle: Text(
                "${_estado(compra['estado'])} · ${_data(context, compra['criadaEm'])}",
              ),
              trailing: const Icon(Icons.chevron_right_rounded),
              onTap: () => Navigator.of(context).push<void>(
                MaterialPageRoute(
                  builder: (_) => _DetalheCompraVagas(
                    api: api,
                    id: compra['transacaoId'] as String,
                  ),
                ),
              ),
            ),
          ),
      ],
    ),
  );
}

class _DetalheCompraVagas extends StatefulWidget {
  const _DetalheCompraVagas({required this.api, required this.id});
  final ParallelMeApi api;
  final String id;

  @override
  State<_DetalheCompraVagas> createState() => _DetalheCompraVagasState();
}

class _DetalheCompraVagasState extends State<_DetalheCompraVagas> {
  String get _caminho => '$_rotaVidasAdicionais/compras/${widget.id}';
  late Future<Dados> _dados = widget.api.obter(_caminho);

  @override
  Widget build(BuildContext context) => Scaffold(
    appBar: AppBar(title: const Text('Compra de vagas')),
    body: Leitura(
      futuro: _dados,
      recarregar: () => setState(() => _dados = widget.api.obter(_caminho)),
      montar: (compra) => ListaPaginada(
        api: widget.api,
        rota: '$_caminho/eventos',
        vazia: 'Nenhum evento registrado.',
        cabecalho: [
          PainelCosmos(
            child: Column(
              crossAxisAlignment: CrossAxisAlignment.start,
              children: [
                _Campo('Vagas', "${compra['vagas']}"),
                _Campo('Situação das vagas', _estado(compra['estado'])),
                _Campo(
                  'Situação do pagamento',
                  _estado(compra['estadoPagamento']),
                ),
                _Campo('Valor', valorComercial(context, compra, 'valor')),
                _Campo('Criada em', _data(context, compra['criadaEm'])),
                _Campo(
                  'Vagas válidas até',
                  _data(context, compra['validaAte']),
                ),
                const SizedBox(height: 12),
                const Text('Identificador da transação'),
                SelectableText(widget.id),
              ],
            ),
          ),
          const SizedBox(height: 16),
          Text(
            'Histórico da compra',
            style: Theme.of(context).textTheme.titleLarge,
          ),
        ],
        montar: (eventos) => Column(
          children: [
            for (final evento in eventos)
              Card(
                child: ListTile(
                  title: Text(_estado(evento['evento'])),
                  subtitle: Text(
                    "${_data(context, evento['dataEvento'])} · ${_estado(evento['statusNovo'])}",
                  ),
                ),
              ),
          ],
        ),
      ),
    ),
  );
}
