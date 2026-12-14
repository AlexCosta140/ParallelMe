import 'package:flutter/material.dart';

import '../api/parallelme_api.dart';
import 'cosmos.dart';
import 'decisoes_ui.dart';

void _abrir(BuildContext context, Widget tela) =>
    Navigator.of(context).push<void>(MaterialPageRoute(builder: (_) => tela));

String _estado(Object? valor) => switch (valor) {
  'INVESTIGANDO' => 'Em investigação',
  'IDENTIFICADO' => 'Identificado',
  'MONITORANDO' => 'Em monitoramento',
  'RESOLVIDO' => 'Resolvido',
  'LEVE' => 'Leve',
  'PARCIAL' => 'Parcial',
  'GRAVE' => 'Grave',
  String texto when texto.isNotEmpty => texto.toLowerCase().replaceAll(
    '_',
    ' ',
  ),
  _ => 'Indisponível',
};

String _impacto(Object? valor) => switch (valor) {
  0 => 'Operacional',
  1 => 'Impacto leve',
  2 => 'Impacto parcial',
  3 => 'Impacto grave',
  _ => 'Situação indisponível',
};

String _horario(BuildContext context, Object? valor) =>
    horarioFormatado(context, valor as String);

class StatusServicoTela extends StatefulWidget {
  const StatusServicoTela({super.key, required this.api});
  final ParallelMeApi api;

  @override
  State<StatusServicoTela> createState() => _StatusServicoState();
}

class _StatusServicoState extends State<StatusServicoTela> {
  late Future<Dados> _dados = _carregar();

  Future<Dados> _carregar() async =>
      objeto(await widget.api.consultarStatus('visao-geral'));

  void _atualizar() => setState(() => _dados = _carregar());

  @override
  Widget build(BuildContext context) => Scaffold(
    appBar: AppBar(
      title: const Text('Status do serviço'),
      actions: [
        IconButton(
          onPressed: _atualizar,
          tooltip: 'Atualizar status',
          icon: const Icon(Icons.refresh_rounded),
        ),
      ],
    ),
    body: Leitura(
      futuro: _dados,
      recarregar: _atualizar,
      montar: (dados) {
        final resumo = objeto(dados['resumoIncidentes']);
        final total =
            (resumo['leves'] as int) +
            (resumo['parciais'] as int) +
            (resumo['graves'] as int);
        final ativos = lista(dados['primeiraPaginaIncidentesAtivos']);
        final manutencoes = lista(dados['manutencoes']);
        return ColunaCentral(
          largura: 820,
          children: [
            PainelCosmos(
              child: Column(
                crossAxisAlignment: CrossAxisAlignment.start,
                children: [
                  Text(
                    total == 0
                        ? 'Nenhum incidente ativo publicado'
                        : 'Incidentes ativos · $total',
                    style: Theme.of(context).textTheme.titleLarge,
                  ),
                  if (total > 0)
                    Text(
                      "${resumo['leves']} leves · ${resumo['parciais']} parciais · ${resumo['graves']} graves",
                    ),
                ],
              ),
            ),
            const SizedBox(height: 12),
            Wrap(
              spacing: 8,
              runSpacing: 8,
              children: [
                OutlinedButton.icon(
                  onPressed: () =>
                      _abrir(context, _ComponentesTela(api: widget.api)),
                  icon: const Icon(Icons.dns_outlined),
                  label: const Text('Componentes'),
                ),
                OutlinedButton.icon(
                  onPressed: () =>
                      _abrir(context, _IncidentesTela(api: widget.api)),
                  icon: const Icon(Icons.history_rounded),
                  label: const Text('Incidentes'),
                ),
              ],
            ),
            for (final incidente in ativos.take(3))
              _CartaoIncidente(api: widget.api, item: incidente),
            const SizedBox(height: 16),
            Text(
              'Manutenções publicadas',
              style: Theme.of(context).textTheme.titleLarge,
            ),
            if (manutencoes.isEmpty)
              const Aviso('Nenhuma manutenção publicada.'),
            OutlinedButton.icon(
              onPressed: () =>
                  _abrir(context, _ManutencoesTela(api: widget.api)),
              icon: const Icon(Icons.build_outlined),
              label: const Text('Ver manutenções'),
            ),
          ],
        );
      },
    ),
  );
}

class _ComponentesTela extends StatelessWidget {
  const _ComponentesTela({required this.api});
  final ParallelMeApi api;

  @override
  Widget build(BuildContext context) => Scaffold(
    appBar: AppBar(title: const Text('Componentes do serviço')),
    body: ListaPaginada(
      api: api,
      rota: 'componentes',
      carregarPagina: (pagina) async =>
          lista(await api.consultarStatus('componentes?pagina=$pagina')),
      vazia: 'Nenhum componente publicado.',
      montar: (itens) => Column(
        children: [
          for (final item in itens)
            Card(
              child: ListTile(
                leading: const Icon(Icons.dns_outlined, color: ciano),
                title: Text(item['nome'] as String),
                subtitle: Text(_impacto(item['impactoAtual'])),
                trailing: const Icon(Icons.chevron_right_rounded),
                onTap: () => _abrir(
                  context,
                  _ComponenteTela(api: api, slug: item['slug'] as String),
                ),
              ),
            ),
        ],
      ),
    ),
  );
}

class _ComponenteTela extends StatefulWidget {
  const _ComponenteTela({required this.api, required this.slug});
  final ParallelMeApi api;
  final String slug;

  @override
  State<_ComponenteTela> createState() => _ComponenteTelaState();
}

class _ComponenteTelaState extends State<_ComponenteTela> {
  String get _caminho => 'componentes/${Uri.encodeComponent(widget.slug)}';
  late Future<Dados> _dados = _carregar();
  Future<Dados> _carregar() async =>
      objeto(await widget.api.consultarStatus(_caminho));

  @override
  Widget build(BuildContext context) => Scaffold(
    appBar: AppBar(title: const Text('Detalhe do componente')),
    body: Leitura(
      futuro: _dados,
      recarregar: () => setState(() => _dados = _carregar()),
      montar: (item) => ListaPaginada(
        api: widget.api,
        rota: '$_caminho/incidentes',
        carregarPagina: (pagina) async => lista(
          await widget.api.consultarStatus(
            '$_caminho/incidentes?incluirResolvidos=true&pagina=$pagina',
          ),
        ),
        vazia: 'Nenhum incidente publicado para este componente.',
        cabecalho: [
          PainelCosmos(
            child: Column(
              crossAxisAlignment: CrossAxisAlignment.start,
              children: [
                Text(
                  item['nome'] as String,
                  style: Theme.of(context).textTheme.titleLarge,
                ),
                Text(_impacto(item['impactoAtual'])),
                if (item['descricao'] case final String descricao
                    when descricao.isNotEmpty)
                  Text(descricao),
              ],
            ),
          ),
          const SizedBox(height: 12),
          Text(
            'Histórico do componente',
            style: Theme.of(context).textTheme.titleMedium,
          ),
        ],
        montar: (itens) => Column(
          children: [
            for (final incidente in itens)
              _CartaoIncidente(api: widget.api, item: incidente),
          ],
        ),
      ),
    ),
  );
}

class _IncidentesTela extends StatefulWidget {
  const _IncidentesTela({required this.api});
  final ParallelMeApi api;

  @override
  State<_IncidentesTela> createState() => _IncidentesTelaState();
}

class _IncidentesTelaState extends State<_IncidentesTela> {
  bool _resolvidos = false;

  @override
  Widget build(BuildContext context) {
    final rota = 'incidentes?incluirResolvidos=$_resolvidos';
    return Scaffold(
      appBar: AppBar(title: const Text('Incidentes do serviço')),
      body: ListaPaginada(
        api: widget.api,
        rota: rota,
        carregarPagina: (pagina) async =>
            lista(await widget.api.consultarStatus('$rota&pagina=$pagina')),
        vazia: _resolvidos
            ? 'Nenhum incidente publicado.'
            : 'Nenhum incidente ativo publicado.',
        cabecalho: [
          SwitchListTile(
            title: const Text('Incluir incidentes resolvidos'),
            value: _resolvidos,
            onChanged: (valor) => setState(() => _resolvidos = valor),
          ),
        ],
        montar: (itens) => Column(
          children: [
            for (final incidente in itens)
              _CartaoIncidente(api: widget.api, item: incidente),
          ],
        ),
      ),
    );
  }
}

class _CartaoIncidente extends StatelessWidget {
  const _CartaoIncidente({required this.api, required this.item});
  final ParallelMeApi api;
  final Dados item;

  @override
  Widget build(BuildContext context) => Card(
    child: ListTile(
      leading: const Icon(Icons.info_outline_rounded, color: ciano),
      title: Text(item['titulo'] as String),
      subtitle: Text(
        "${_estado(item['estado'])} · ${_horario(context, item['alteradoEm'])}",
      ),
      trailing: const Icon(Icons.chevron_right_rounded),
      onTap: () => _abrir(
        context,
        _IncidenteTela(api: api, id: item['incidenteId'] as String),
      ),
    ),
  );
}

class _IncidenteTela extends StatefulWidget {
  const _IncidenteTela({required this.api, required this.id});
  final ParallelMeApi api;
  final String id;

  @override
  State<_IncidenteTela> createState() => _IncidenteTelaState();
}

class _IncidenteTelaState extends State<_IncidenteTela> {
  int _pagina = 1;
  late Future<Dados> _dados = _carregar();

  Future<Dados> _carregar() async => objeto(
    await widget.api.consultarStatus(
      'incidentes/${Uri.encodeComponent(widget.id)}?pagina=$_pagina',
    ),
  );

  void _ir(int pagina) => setState(() {
    _pagina = pagina;
    _dados = _carregar();
  });

  @override
  Widget build(BuildContext context) => Scaffold(
    appBar: AppBar(title: const Text('Detalhe do incidente')),
    body: Leitura(
      futuro: _dados,
      recarregar: () => _ir(_pagina),
      montar: (dados) {
        final incidente = objeto(dados['incidente']);
        final eventos = lista(dados['atualizacoes']);
        return ColunaCentral(
          largura: 820,
          children: [
            PainelCosmos(
              child: Column(
                crossAxisAlignment: CrossAxisAlignment.start,
                children: [
                  Text(
                    incidente['titulo'] as String,
                    style: Theme.of(context).textTheme.titleLarge,
                  ),
                  Text("Situação · ${_estado(incidente['estado'])}"),
                  Text("Impacto · ${_estado(incidente['impacto'])}"),
                  Text(
                    "Publicado em ${_horario(context, incidente['publicadoEm'])}",
                  ),
                  if (incidente['resolvidoEm'] != null)
                    Text(
                      "Resolvido em ${_horario(context, incidente['resolvidoEm'])}",
                    ),
                ],
              ),
            ),
            const SizedBox(height: 14),
            Text(
              'Atualizações',
              style: Theme.of(context).textTheme.titleMedium,
            ),
            if (eventos.isEmpty)
              const Aviso('Nenhuma atualização nesta página.'),
            for (final evento in eventos)
              Card(
                child: ListTile(
                  title: Text(
                    "${_estado(evento['estado'])} · ${_horario(context, evento['registradaEm'])}",
                  ),
                  subtitle: SelectableText(evento['mensagem'] as String),
                ),
              ),
            if (_pagina > 1 || eventos.length == 30)
              Paginacao(
                pagina: _pagina,
                temProxima: eventos.length == 30 && _pagina < 10000,
                ir: _ir,
              ),
          ],
        );
      },
    ),
  );
}

class _ManutencoesTela extends StatefulWidget {
  const _ManutencoesTela({required this.api});
  final ParallelMeApi api;

  @override
  State<_ManutencoesTela> createState() => _ManutencoesTelaState();
}

class _ManutencoesTelaState extends State<_ManutencoesTela> {
  late Future<List<Dados>> _dados = _carregar();
  Future<List<Dados>> _carregar() async =>
      lista(await widget.api.consultarStatus('manutencoes'));

  @override
  Widget build(BuildContext context) => Scaffold(
    appBar: AppBar(title: const Text('Manutenções publicadas')),
    body: Leitura(
      futuro: _dados,
      recarregar: () => setState(() => _dados = _carregar()),
      montar: (avisos) => ColunaCentral(
        largura: 780,
        children: [
          if (avisos.isEmpty) const Aviso('Nenhuma manutenção publicada.'),
          for (final aviso in avisos)
            Card(
              child: ListTile(
                leading: const Icon(Icons.build_outlined, color: ciano),
                title: Text(aviso['titulo'] as String),
                subtitle: Text(_horario(context, aviso['inicioEm'])),
                trailing: const Icon(Icons.chevron_right_rounded),
                onTap: () => _abrir(context, _DetalheManutencao(aviso: aviso)),
              ),
            ),
        ],
      ),
    ),
  );
}

class _DetalheManutencao extends StatelessWidget {
  const _DetalheManutencao({required this.aviso});
  final Dados aviso;

  @override
  Widget build(BuildContext context) => Scaffold(
    appBar: AppBar(title: const Text('Detalhe da manutenção')),
    body: ColunaCentral(
      largura: 760,
      children: [
        PainelCosmos(
          child: Column(
            crossAxisAlignment: CrossAxisAlignment.start,
            children: [
              Text(
                aviso['titulo'] as String,
                style: Theme.of(context).textTheme.headlineSmall,
              ),
              const SizedBox(height: 12),
              Text("Início · ${_horario(context, aviso['inicioEm'])}"),
              Text("Fim · ${_horario(context, aviso['fimEm'])}"),
              const Divider(),
              SelectableText(aviso['mensagem'] as String),
            ],
          ),
        ),
      ],
    ),
  );
}
