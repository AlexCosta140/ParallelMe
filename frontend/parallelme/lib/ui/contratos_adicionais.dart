part of 'comercial.dart';

class ContratosAdicionaisTela extends StatelessWidget {
  const ContratosAdicionaisTela({
    super.key,
    required this.api,
    this.iniciarEmEspaco = false,
  });

  final ParallelMeApi api;
  final bool iniciarEmEspaco;

  @override
  Widget build(BuildContext context) => DefaultTabController(
    length: 2,
    initialIndex: iniciarEmEspaco ? 1 : 0,
    child: Scaffold(
      appBar: AppBar(
        title: const Text('Contratos adicionais'),
        bottom: const TabBar(
          tabs: [
            Tab(text: 'Vidas'),
            Tab(text: 'Armazenamento'),
          ],
        ),
      ),
      body: TabBarView(
        children: [
          _ContratosAdicionais(api: api, espaco: false),
          _ContratosAdicionais(api: api, espaco: true),
        ],
      ),
    ),
  );
}

class _ContratosAdicionais extends StatefulWidget {
  const _ContratosAdicionais({required this.api, required this.espaco});
  final ParallelMeApi api;
  final bool espaco;

  @override
  State<_ContratosAdicionais> createState() => _ContratosAdicionaisState();
}

class _ContratosAdicionaisState extends State<_ContratosAdicionais> {
  static const _situacoes = {
    'PENDENTE': 'Pendente',
    'ATIVA': 'Ativo',
    'CANCELAMENTO_AGENDADO': 'Cancelamento agendado',
    'CANCELADA': 'Cancelado',
    'SUSPENSA': 'Suspenso',
    'EXPIRADA': 'Expirado',
  };
  String? _status;

  String get _caminho => widget.espaco
      ? '$_rota/armazenamento/contratos'
      : '$_rota/vidas-adicionais/contratos';

  @override
  Widget build(BuildContext context) => ListaPaginada(
    api: widget.api,
    rota: _status == null ? _caminho : '$_caminho?status=$_status',
    vazia: _status == null
        ? 'Nenhum contrato registrado.'
        : 'Nenhum contrato nesta situação.',
    cabecalho: [
      DropdownButtonFormField<String>(
        initialValue: _status ?? '',
        isExpanded: true,
        decoration: const InputDecoration(labelText: 'Situação do contrato'),
        items: [
          const DropdownMenuItem(value: '', child: Text('Todas')),
          for (final item in _situacoes.entries)
            if (widget.espaco || item.key != 'EXPIRADA')
              DropdownMenuItem(value: item.key, child: Text(item.value)),
        ],
        onChanged: (status) =>
            setState(() => _status = status == '' ? null : status),
      ),
      const SizedBox(height: 12),
    ],
    montar: (contratos) => Column(
      children: [
        for (final item in contratos)
          Card(
            child: ListTile(
              leading: Icon(
                widget.espaco
                    ? Icons.storage_rounded
                    : Icons.add_circle_outline_rounded,
                color: ciano,
              ),
              title: Text(
                widget.espaco ? item['nomePacote'] as String : 'Vida adicional',
              ),
              subtitle: Text(
                [
                  _situacoes[item['status']] ?? _estado(item['status']),
                  _data(
                    context,
                    item[widget.espaco ? 'contratadoEm' : 'contratadaEm'],
                  ),
                ].join(' · '),
              ),
              trailing: const Icon(Icons.chevron_right_rounded),
              onTap: () => Navigator.of(context).push<void>(
                MaterialPageRoute(
                  builder: (_) => _DetalheContratoAdicional(
                    api: widget.api,
                    espaco: widget.espaco,
                    rota: "$_caminho/${item['id']}",
                  ),
                ),
              ),
            ),
          ),
      ],
    ),
  );
}

class _DetalheContratoAdicional extends StatefulWidget {
  const _DetalheContratoAdicional({
    required this.api,
    required this.espaco,
    required this.rota,
  });
  final ParallelMeApi api;
  final bool espaco;
  final String rota;

  @override
  State<_DetalheContratoAdicional> createState() =>
      _DetalheContratoAdicionalState();
}

class _DetalheContratoAdicionalState extends State<_DetalheContratoAdicional> {
  late Future<Dados> _dados = widget.api.obter(widget.rota);

  @override
  Widget build(BuildContext context) => Scaffold(
    appBar: AppBar(title: const Text('Detalhe do contrato')),
    body: Leitura(
      futuro: _dados,
      recarregar: () => setState(() => _dados = widget.api.obter(widget.rota)),
      montar: (contrato) {
        final datas = {
          'Contratação': widget.espaco ? 'contratadoEm' : 'contratadaEm',
          'Início da vigência': 'inicio',
          'Fim da vigência': 'fim',
          if (widget.espaco) ...{
            'Próxima renovação': 'proximaRenovacao',
            'Cancelamento': 'cancelamento',
          } else
            'Data efetiva do cancelamento': 'cancelamentoEfetivo',
        };
        return ColunaCentral(
          largura: 740,
          children: [
            PainelCosmos(
              child: Column(
                crossAxisAlignment: CrossAxisAlignment.start,
                children: [
                  Text(
                    widget.espaco
                        ? contrato['nomePacote'] as String
                        : 'Vida adicional',
                    style: Theme.of(context).textTheme.headlineSmall,
                  ),
                  const SizedBox(height: 12),
                  _Campo(
                    'Situação',
                    _ContratosAdicionaisState._situacoes[contrato['status']] ??
                        _estado(contrato['status']),
                  ),
                  if (widget.espaco)
                    _Campo(
                      'Espaço contratado',
                      formatarBytes(contrato['bytesPacote'] as num),
                    )
                  else
                    _Campo(
                      'Mensalidade',
                      valorComercial(context, contrato, 'valorMensal'),
                    ),
                  for (final data in datas.entries)
                    if (contrato[data.value] != null)
                      _Campo(data.key, _data(context, contrato[data.value])),
                  if (!widget.espaco &&
                      contrato['cancelamentoAgendado'] == true)
                    const Aviso('Este contrato tem um cancelamento agendado.'),
                  const SizedBox(height: 12),
                  const Text('Identificador do contrato'),
                  SelectableText("${contrato['id']}"),
                ],
              ),
            ),
          ],
        );
      },
    ),
  );
}
