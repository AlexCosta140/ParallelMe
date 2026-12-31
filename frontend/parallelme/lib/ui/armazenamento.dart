import 'package:flutter/material.dart';

import '../api/parallelme_api.dart';
import 'cosmos.dart';
import 'comercial.dart';
import 'preferencias_visuais.dart';

const _rota = 'api/comercial/armazenamento';

String _data(BuildContext context, Object? valor) {
  final data = valor is String ? DateTime.tryParse(valor) : null;
  return data == null ? 'Data indisponível' : dataPreferida(context, data);
}

String _iso(DateTime data) => data.toIso8601String().split('T').first;

String _periodo(BuildContext context, Dados ciclo) =>
    '${_data(context, ciclo['inicio'])} a ${_data(context, ciclo['fim'])}';

String _rotulo(Object? codigo) {
  if (codigo is! String || codigo.isEmpty) return 'Indisponível';
  final texto = codigo.replaceAll('_', ' ').toLowerCase();
  return texto[0].toUpperCase() + texto.substring(1);
}

class ArmazenamentoTela extends StatelessWidget {
  const ArmazenamentoTela({super.key, required this.api});
  final ParallelMeApi api;

  @override
  Widget build(BuildContext context) => DefaultTabController(
    length: 4,
    child: Scaffold(
      appBar: AppBar(
        title: const Text('Armazenamento'),
        actions: [
          IconButton(
            tooltip: 'Contratos adicionais',
            icon: const Icon(Icons.receipt_long_outlined),
            onPressed: () => Navigator.of(context).push<void>(
              MaterialPageRoute(
                builder: (_) =>
                    ContratosAdicionaisTela(api: api, iniciarEmEspaco: true),
              ),
            ),
          ),
          IconButton(
            tooltip: 'Espaço extra',
            icon: const Icon(Icons.add_circle_outline_rounded),
            onPressed: () => Navigator.of(context).push<void>(
              MaterialPageRoute(builder: (_) => _EspacoExtra(api: api)),
            ),
          ),
        ],
        bottom: const TabBar(
          isScrollable: true,
          tabs: [
            Tab(text: 'Consumo'),
            Tab(text: 'Ciclos'),
            Tab(text: 'Movimentações'),
            Tab(text: 'Alertas'),
          ],
        ),
      ),
      body: TabBarView(
        children: [
          _Consumo(api: api),
          _Ciclos(api: api),
          _Movimentos(api: api),
          _Alertas(api: api),
        ],
      ),
    ),
  );
}

class _Consumo extends StatefulWidget {
  const _Consumo({required this.api});
  final ParallelMeApi api;
  @override
  State<_Consumo> createState() => _ConsumoState();
}

class _ConsumoState extends State<_Consumo> {
  late Future<List<Dados>> _dados = _carregar();

  Future<List<Dados>> _carregar() => widget.api.listar('$_rota/consumo/midias');

  @override
  Widget build(BuildContext context) => Leitura(
    futuro: _dados,
    recarregar: () => setState(() => _dados = _carregar()),
    montar: (midias) => ColunaCentral(
      largura: 860,
      children: [
        PainelCosmos(
          child: Column(
            crossAxisAlignment: CrossAxisAlignment.start,
            children: [
              Text(
                'Consumo por tipo de mídia',
                style: Theme.of(context).textTheme.headlineSmall,
              ),
              const SizedBox(height: 16),
              _Linha(
                'Arquivos ativos',
                formatarBytes(
                  midias.fold<num>(
                    0,
                    (soma, item) => soma + (item['bytesAtivos'] as num),
                  ),
                ),
              ),
              _Linha(
                'Arquivos na lixeira',
                formatarBytes(
                  midias.fold<num>(
                    0,
                    (soma, item) => soma + (item['bytesNaLixeira'] as num),
                  ),
                ),
              ),
            ],
          ),
        ),
        const SizedBox(height: 12),
        if (midias.isEmpty) const Aviso('Nenhum arquivo contabilizado.'),
        for (final midia in midias)
          Card(
            child: ListTile(
              leading: Icon(switch (midia['categoria']) {
                'imagem' => Icons.image_outlined,
                'video' => Icons.videocam_outlined,
                'audio' => Icons.headphones_rounded,
                'documento' => Icons.description_outlined,
                _ => Icons.folder_outlined,
              }, color: ciano),
              title: Text(switch (midia['categoria']) {
                'imagem' => 'Imagens',
                'video' => 'Vídeos',
                'audio' => 'Áudios',
                'documento' => 'Documentos',
                _ => 'Outros arquivos',
              }),
              subtitle: Text(
                "${midia['arquivosAtivos']} em uso · ${formatarBytes(midia['bytesAtivos'] as num)}\n"
                "${midia['arquivosNaLixeira']} na lixeira · ${formatarBytes(midia['bytesNaLixeira'] as num)}",
              ),
            ),
          ),
      ],
    ),
  );
}

class _Ciclos extends StatelessWidget {
  const _Ciclos({required this.api});
  final ParallelMeApi api;

  @override
  Widget build(BuildContext context) => ListaPaginada(
    api: api,
    rota: '$_rota/ciclos',
    vazia: 'Nenhum ciclo de armazenamento registrado.',
    montar: (ciclos) => Column(
      children: [
        for (final ciclo in ciclos)
          Card(
            child: ListTile(
              leading: const Icon(Icons.date_range_outlined, color: ciano),
              title: Text(_periodo(context, ciclo)),
              subtitle: Text(_rotulo(ciclo['status'])),
              trailing: const Icon(Icons.chevron_right_rounded),
              onTap: () => Navigator.of(context).push<void>(
                MaterialPageRoute(
                  builder: (_) => _Detalhe(
                    api: api,
                    rota: '$_rota/ciclos/${ciclo['cicloId']}',
                    ciclo: true,
                  ),
                ),
              ),
            ),
          ),
      ],
    ),
  );
}

class _Movimentos extends StatefulWidget {
  const _Movimentos({required this.api});
  final ParallelMeApi api;

  @override
  State<_Movimentos> createState() => _MovimentosState();
}

class _MovimentosState extends State<_Movimentos> {
  DateTimeRange? _periodoFiltro;

  Future<void> _filtrar() async {
    final hoje = DateTime.now();
    final periodo = await showDateRangePicker(
      context: context,
      firstDate: DateTime(2000),
      lastDate: DateTime(hoje.year + 1, 12, 31),
      initialDateRange: _periodoFiltro,
    );
    if (mounted && periodo != null) setState(() => _periodoFiltro = periodo);
  }

  @override
  Widget build(BuildContext context) {
    final filtro = _periodoFiltro;
    return ListaPaginada(
      api: widget.api,
      rota: filtro == null
          ? '$_rota/movimentos'
          : '$_rota/movimentos?de=${_iso(filtro.start)}&ate=${_iso(filtro.end)}',
      vazia: filtro == null
          ? 'Nenhuma movimentação registrada.'
          : 'Nenhuma movimentação neste período.',
      cabecalho: [
        Wrap(
          spacing: 8,
          runSpacing: 8,
          children: [
            OutlinedButton.icon(
              onPressed: _filtrar,
              icon: const Icon(Icons.calendar_month_outlined),
              label: Text(
                filtro == null
                    ? 'Filtrar por período'
                    : '${dataPreferida(context, filtro.start)} a ${dataPreferida(context, filtro.end)}',
              ),
            ),
            if (filtro != null)
              TextButton(
                onPressed: () => setState(() => _periodoFiltro = null),
                child: const Text('Limpar período'),
              ),
          ],
        ),
        const SizedBox(height: 12),
      ],
      montar: (movimentos) => Column(
        children: [
          for (final item in movimentos)
            Card(
              child: ListTile(
                leading: const Icon(Icons.swap_vert_rounded, color: ciano),
                title: Text(_rotulo(item['tipo'])),
                subtitle: Text(
                  "${_data(context, item['data'])} · ${formatarBytes(item['quantidadeBytes'] as num)}",
                ),
                trailing: const Icon(Icons.chevron_right_rounded),
                onTap: () => Navigator.of(context).push<void>(
                  MaterialPageRoute(
                    builder: (_) => _Detalhe(
                      api: widget.api,
                      rota: '$_rota/movimentos/${item['movimentoId']}',
                      ciclo: false,
                    ),
                  ),
                ),
              ),
            ),
        ],
      ),
    );
  }
}

class _Alertas extends StatelessWidget {
  const _Alertas({required this.api});
  final ParallelMeApi api;

  @override
  Widget build(BuildContext context) => ListaPaginada(
    api: api,
    rota: '$_rota/alertas',
    vazia: 'Nenhum alerta de cota registrado.',
    montar: (alertas) => Column(
      children: [
        for (final alerta in alertas)
          Card(
            child: ListTile(
              leading: const Icon(Icons.notifications_outlined, color: ciano),
              title: Text("${alerta['percentual']}% da cota atingida"),
              subtitle: Text(
                "${_data(context, alerta['data'])} · ${alerta['lida'] == true ? 'Lido' : 'Não lido'}${alerta['arquivada'] == true ? ' · Arquivado' : ''}",
              ),
            ),
          ),
      ],
    ),
  );
}

class _Detalhe extends StatefulWidget {
  const _Detalhe({required this.api, required this.rota, required this.ciclo});
  final ParallelMeApi api;
  final String rota;
  final bool ciclo;

  @override
  State<_Detalhe> createState() => _DetalheState();
}

class _DetalheState extends State<_Detalhe> {
  late Future<Dados> _dados = widget.api.obter(widget.rota);

  @override
  Widget build(BuildContext context) => Scaffold(
    appBar: AppBar(
      title: Text(widget.ciclo ? 'Ciclo de armazenamento' : 'Movimentação'),
    ),
    body: Leitura(
      futuro: _dados,
      recarregar: () => setState(() => _dados = widget.api.obter(widget.rota)),
      montar: (dados) => ColunaCentral(
        largura: 760,
        children: [
          PainelCosmos(
            child: Column(
              crossAxisAlignment: CrossAxisAlignment.start,
              children: [
                Text(
                  widget.ciclo
                      ? _periodo(context, dados)
                      : _rotulo(dados['tipo']),
                  style: Theme.of(context).textTheme.headlineSmall,
                ),
                const SizedBox(height: 16),
                if (widget.ciclo) ...[
                  _Linha('Situação', _rotulo(dados['status'])),
                  _Linha(
                    'Cota do plano',
                    formatarBytes(dados['cotaPlanoBytes'] as num),
                  ),
                  _Linha(
                    'Cota adicional',
                    formatarBytes(dados['cotaAdicionalBytes'] as num),
                  ),
                  _Linha(
                    'Espaço utilizado',
                    formatarBytes(dados['utilizadosBytes'] as num),
                  ),
                  _Linha(
                    'Espaço reservado',
                    formatarBytes(dados['reservadosBytes'] as num),
                  ),
                ] else ...[
                  _Linha('Data', _data(context, dados['data'])),
                  _Linha(
                    'Quantidade',
                    formatarBytes(dados['quantidadeBytes'] as num),
                  ),
                ],
              ],
            ),
          ),
        ],
      ),
    ),
  );
}

class _Linha extends StatelessWidget {
  const _Linha(this.rotulo, this.valor);
  final String rotulo;
  final String valor;

  @override
  Widget build(BuildContext context) => Padding(
    padding: const EdgeInsets.symmetric(vertical: 4),
    child: Row(
      children: [
        Expanded(child: Text(rotulo)),
        const SizedBox(width: 12),
        Text(valor, style: Theme.of(context).textTheme.titleSmall),
      ],
    ),
  );
}

class _EspacoExtra extends StatelessWidget {
  const _EspacoExtra({required this.api});
  final ParallelMeApi api;

  @override
  Widget build(BuildContext context) => DefaultTabController(
    length: 3,
    child: Scaffold(
      appBar: AppBar(
        title: const Text('Espaço extra'),
        bottom: const TabBar(
          tabs: [
            Tab(text: 'Pacotes'),
            Tab(text: 'Vigentes'),
            Tab(text: 'Histórico'),
          ],
        ),
      ),
      body: TabBarView(
        children: [
          ListaPaginada(
            api: api,
            rota: '$_rota/pacotes',
            vazia: 'Nenhum pacote de espaço disponível.',
            montar: (pacotes) => Column(
              children: [
                for (final pacote in pacotes)
                  Card(
                    child: ListTile(
                      leading: const Icon(Icons.storage_rounded, color: ciano),
                      title: Text(pacote['nome'] as String),
                      subtitle: Text(
                        formatarBytes(pacote['espacoBytes'] as num),
                      ),
                      trailing: const Icon(Icons.chevron_right_rounded),
                      onTap: () => Navigator.of(context).push<void>(
                        MaterialPageRoute(
                          builder: (_) => _CotacaoEspaco(
                            api: api,
                            pacoteId: pacote['pacoteEspacoId'] as int,
                          ),
                        ),
                      ),
                    ),
                  ),
              ],
            ),
          ),
          _ComprasEspaco(api: api, apenasVigentes: true),
          _ComprasEspaco(api: api, apenasVigentes: false),
        ],
      ),
    ),
  );
}

class _CotacaoEspaco extends StatefulWidget {
  const _CotacaoEspaco({required this.api, required this.pacoteId});
  final ParallelMeApi api;
  final int pacoteId;

  @override
  State<_CotacaoEspaco> createState() => _CotacaoEspacoState();
}

class _CotacaoEspacoState extends State<_CotacaoEspaco> {
  late Future<Dados?> _dados = _cotar();

  Future<Dados?> _cotar() async {
    try {
      return await widget.api.obter(
        '$_rota/pacotes/${widget.pacoteId}/cotacao',
      );
    } on ApiFalha catch (erro) {
      if (erro.status == 404) return null;
      rethrow;
    }
  }

  void _atualizar() => setState(() => _dados = _cotar());

  Future<void> _comprar(Dados cotacao) async {
    await Navigator.of(context).push<void>(
      MaterialPageRoute(
        builder: (_) => CheckoutComercialTela.espaco(
          api: widget.api,
          pacoteId: widget.pacoteId,
          valor: cotacao['valor'] as num,
          nome: cotacao['nome'] as String,
          preco: valorComercial(context, cotacao, 'valor'),
        ),
      ),
    );
    if (mounted) _atualizar();
  }

  @override
  Widget build(BuildContext context) => Scaffold(
    appBar: AppBar(
      title: const Text('Cotação de espaço extra'),
      actions: [
        IconButton(
          tooltip: 'Atualizar cotação',
          onPressed: _atualizar,
          icon: const Icon(Icons.refresh_rounded),
        ),
      ],
    ),
    body: Leitura<Dados?>(
      futuro: _dados,
      recarregar: _atualizar,
      montar: (cotacao) => ColunaCentral(
        largura: 720,
        children: [
          if (cotacao == null)
            const Aviso(
              'Este pacote está indisponível para a sua conta no momento.',
            )
          else
            PainelCosmos(
              child: Column(
                crossAxisAlignment: CrossAxisAlignment.start,
                children: [
                  Text(
                    cotacao['nome'] as String,
                    style: Theme.of(context).textTheme.headlineSmall,
                  ),
                  const SizedBox(height: 12),
                  _Linha(
                    'Espaço adicional',
                    formatarBytes(cotacao['espacoBytes'] as num),
                  ),
                  _Linha(
                    'Valor mensal de referência',
                    valorComercial(context, cotacao, 'valorMensal'),
                  ),
                  _Linha(
                    'Valor proporcional',
                    valorComercial(context, cotacao, 'valor'),
                  ),
                  _Linha(
                    'Espaço válido até',
                    _data(context, cotacao['validaAte']),
                  ),
                  const SizedBox(height: 12),
                  FilledButton(
                    onPressed: () => _comprar(cotacao),
                    child: const Text('Revisar compra simulada'),
                  ),
                ],
              ),
            ),
        ],
      ),
    ),
  );
}

class _ComprasEspaco extends StatelessWidget {
  const _ComprasEspaco({required this.api, required this.apenasVigentes});
  final ParallelMeApi api;
  final bool apenasVigentes;

  @override
  Widget build(BuildContext context) => ListaPaginada(
    api: api,
    rota: apenasVigentes ? '$_rota/compras/vigentes' : '$_rota/compras',
    vazia: apenasVigentes
        ? 'Nenhum pacote vigente.'
        : 'Nenhuma compra de espaço registrada.',
    montar: (compras) => Column(
      children: [
        for (final compra in compras)
          Card(
            child: ListTile(
              title: Text(compra['nome'] as String),
              subtitle: Text(
                "${_rotulo(compra['estado'])} · ${formatarBytes(compra['espacoBytes'] as num)}",
              ),
              trailing: const Icon(Icons.chevron_right_rounded),
              onTap: () => Navigator.of(context).push<void>(
                MaterialPageRoute(
                  builder: (_) => _CompraEspaco(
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

class _CompraEspaco extends StatefulWidget {
  const _CompraEspaco({required this.api, required this.id});
  final ParallelMeApi api;
  final String id;

  @override
  State<_CompraEspaco> createState() => _CompraEspacoState();
}

class _CompraEspacoState extends State<_CompraEspaco> {
  String get _caminho => '$_rota/compras/${widget.id}';
  late Future<Dados> _dados = widget.api.obter(_caminho);

  @override
  Widget build(BuildContext context) => Scaffold(
    appBar: AppBar(title: const Text('Compra de espaço')),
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
                Text(
                  compra['nome'] as String,
                  style: Theme.of(context).textTheme.headlineSmall,
                ),
                const SizedBox(height: 12),
                _Linha(
                  'Espaço adicional',
                  formatarBytes(compra['espacoBytes'] as num),
                ),
                _Linha('Valor', valorComercial(context, compra, 'valor')),
                _Linha('Situação do pacote', _rotulo(compra['estado'])),
                _Linha('Pagamento', _rotulo(compra['estadoPagamento'])),
                _Linha(
                  'Espaço válido até',
                  _data(context, compra['validaAte']),
                ),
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
                  title: Text(_rotulo(evento['evento'])),
                  subtitle: Text(
                    "${_data(context, evento['dataEvento'])} · ${_rotulo(evento['estadoNovo'])}",
                  ),
                ),
              ),
          ],
        ),
      ),
    ),
  );
}
