import 'dart:convert';

import 'package:flutter/material.dart';

import '../api/parallelme_api.dart';
import '../api/uuid.dart';
import 'anexos_chamado.dart';
import 'cosmos.dart';
import 'decisoes_ui.dart';
import 'finalizacao_fluxo.dart';

part 'operacao_administrativa.dart';
part 'analises_operacionais.dart';
part 'consultas_operacionais.dart';
part 'consultas_gestao.dart';
part 'consultas_comerciais_admin.dart';
part 'formularios_gestao.dart';
part 'acoes_gestao.dart';
part 'privacidade_continuidade_admin.dart';
part 'atendimento_conciliacao_admin.dart';
part 'catalogos_admin.dart';
part 'restauracao_parametros.dart';

const _base = 'api/admin/sistema';
const _acesso = 'api/admin/me/permissoes';

void _abrir(BuildContext context, Widget tela) {
  Navigator.of(context).push<void>(MaterialPageRoute(builder: (_) => tela));
}

enum _Modulo {
  perfis(
    'perfis',
    'Perfis administrativos',
    'Perfil administrativo',
    'perfilId',
    'CONSULTAR_PERFIS',
    Icons.badge_outlined,
  ),
  permissoes(
    'permissoes',
    'Catálogo de permissões',
    'Permissão administrativa',
    'permissaoId',
    'CONSULTAR_PERMISSOES',
    Icons.key_outlined,
  ),
  administradores(
    'administradores',
    'Administradores',
    'Administrador',
    'administradorId',
    'CONSULTAR_ADMINISTRADORES',
    Icons.group_outlined,
  ),
  auditoria(
    'auditoria',
    'Auditoria administrativa',
    'Evento de auditoria',
    'eventoId',
    'CONSULTAR_AUDITORIA',
    Icons.history_rounded,
  );

  const _Modulo(
    this.rota,
    this.titulo,
    this.detalhe,
    this.id,
    this.permissao,
    this.icone,
  );
  final String rota;
  final String titulo;
  final String detalhe;
  final String id;
  final String permissao;
  final IconData icone;

  bool permitido(Set<String> codigos) => codigos.contains('SISTEMA.$permissao');

  String nome(Dados item) => this == auditoria
      ? item['acao'] as String
      : item['nome'] as String? ?? 'Administrador ${item['administradorId']}';

  String? subtitulo(BuildContext context, Dados item) => switch (this) {
    auditoria =>
      "${item['modulo']} · ${horarioFormatado(context, item['dataEvento'] as String)}",
    permissoes =>
      "${item['modulo']} · ${item['ativa'] == true ? 'Ativa' : 'Inativa'}",
    _ => item['ativo'] == true ? 'Ativo' : 'Inativo',
  };
}

class AcessoPainelAdministrativo extends StatefulWidget {
  const AcessoPainelAdministrativo({super.key, required this.api});
  final ParallelMeApi api;

  @override
  State<AcessoPainelAdministrativo> createState() => _AcessoPainelState();
}

class _AcessoPainelState extends State<AcessoPainelAdministrativo> {
  late Future<List<Dados>> _permissoes = widget.api.listar(_acesso);

  @override
  void didUpdateWidget(covariant AcessoPainelAdministrativo oldWidget) {
    super.didUpdateWidget(oldWidget);
    if (oldWidget.api != widget.api) _permissoes = widget.api.listar(_acesso);
  }

  @override
  Widget build(BuildContext context) => FutureBuilder<List<Dados>>(
    future: _permissoes,
    builder: (context, estado) {
      final permissoes = estado.data;
      if (estado.connectionState != ConnectionState.done ||
          permissoes == null ||
          permissoes.isEmpty) {
        return const SizedBox.shrink();
      }
      return Card(
        child: ListTile(
          leading: const Icon(
            Icons.admin_panel_settings_outlined,
            color: ciano,
          ),
          title: const Text('Painel administrativo'),
          trailing: const Icon(Icons.chevron_right_rounded),
          onTap: () => _abrir(context, _PainelAdministrativo(api: widget.api)),
        ),
      );
    },
  );
}

class _PainelAdministrativo extends StatefulWidget {
  const _PainelAdministrativo({required this.api});
  final ParallelMeApi api;
  @override
  State<_PainelAdministrativo> createState() => _PainelAdministrativoState();
}

class _PainelAdministrativoState extends State<_PainelAdministrativo> {
  late Future<List<Dados>> _dados = widget.api.listar(_acesso);

  @override
  Widget build(BuildContext context) => Scaffold(
    appBar: AppBar(title: const Text('Painel administrativo')),
    body: Leitura(
      futuro: _dados,
      recarregar: () => setState(() => _dados = widget.api.listar(_acesso)),
      montar: (itens) {
        final codigos = {for (final item in itens) item['codigo'] as String};
        return ColunaCentral(
          largura: 800,
          children: [
            _atalho(
              'Minhas permissões',
              Icons.verified_user_outlined,
              () => _abrir(context, _PermissoesEfetivas(api: widget.api)),
            ),
            for (final modulo in _Modulo.values)
              if (modulo.permitido(codigos))
                _atalho(
                  modulo.titulo,
                  modulo.icone,
                  () => _abrir(
                    context,
                    _CatalogoAdministrativo(
                      api: widget.api,
                      modulo: modulo,
                      codigos: codigos,
                    ),
                  ),
                ),
            if (codigos.contains(_gerirModoConversas))
              _atalho(
                'Modo da IA das conversas',
                Icons.auto_awesome_outlined,
                () => _abrir(
                  context,
                  _ConsultaOperacionalTela(
                    api: widget.api,
                    chave: 'modo-conversas-ia',
                    codigos: codigos,
                  ),
                ),
              ),
            ..._atalhosOperacionais(context, widget.api, codigos),
            if (codigos.contains(_prepararDesidentificacao) ||
                codigos.contains(_revisarDesidentificacao))
              Card(
                child: ExpansionTile(
                  leading: const Icon(Icons.privacy_tip_outlined, color: ciano),
                  title: const Text('Desidentificação de contas'),
                  children: [
                    for (final chave in ['contas-encerradas', 'pedidos-desidentificacao'])
                      ListTile(
                        title: Text(_consultasPrivacidade[chave]!.titulo),
                        trailing: const Icon(Icons.chevron_right_rounded),
                        onTap: () => _abrir(
                          context,
                          _ConsultaOperacionalTela(
                            api: widget.api,
                            chave: chave,
                            codigos: codigos,
                          ),
                        ),
                      ),
                  ],
                ),
              ),
          ],
        );
      },
    ),
  );
}

Widget _atalho(String titulo, IconData icone, VoidCallback abrir) => Card(
  child: ListTile(
    leading: Icon(icone, color: ciano),
    title: Text(titulo),
    trailing: const Icon(Icons.chevron_right_rounded),
    onTap: abrir,
  ),
);

class _CatalogoAdministrativo extends StatefulWidget {
  const _CatalogoAdministrativo({
    required this.api,
    required this.modulo,
    required this.codigos,
    this.rota,
    this.titulo,
  });
  final ParallelMeApi api;
  final _Modulo modulo;
  final Set<String> codigos;
  final String? rota;
  final String? titulo;

  @override
  State<_CatalogoAdministrativo> createState() =>
      _CatalogoAdministrativoState();
}

class _CatalogoAdministrativoState extends State<_CatalogoAdministrativo> {
  int _versaoAcoes = 0;
  bool _inativos = false;
  DateTimeRange? _periodo;
  String? _moduloFiltro;
  _Modulo get _modulo => widget.modulo;

  Future<void> _filtrar() async {
    final periodo = await _escolherPeriodo(context, _periodo);
    if (mounted && periodo != null) setState(() => _periodo = periodo);
  }

  @override
  Widget build(BuildContext context) {
    final raiz = widget.rota ?? '$_base/${_modulo.rota}';
    final rota = Uri(
      path: raiz,
      queryParameters: {
        if (_inativos)
          (_modulo == _Modulo.permissoes
                  ? 'incluirInativas'
                  : 'incluirInativos'):
              'true',
        ..._parametrosPeriodo(_periodo),
        if (_moduloFiltro != null) 'modulo': _moduloFiltro!,
      },
    ).toString();
    return Scaffold(
      appBar: AppBar(title: Text(widget.titulo ?? _modulo.titulo)),
      body: ListaPaginada(
        api: widget.api,
        rota: rota,
        versao: _versaoAcoes,
        vazia: 'Nenhum registro encontrado.',
        cabecalho: [
          if (_modulo == _Modulo.auditoria) ...[
            _FiltroPeriodo(
              periodo: _periodo,
              escolher: _filtrar,
              limpar: () => setState(() => _periodo = null),
            ),
            _FiltroModulo(
              alterar: (modulo) => setState(() => _moduloFiltro = modulo),
            ),
            Wrap(
              spacing: 8,
              runSpacing: 8,
              children: [
                for (final porAcao in [false, true])
                  OutlinedButton(
                    onPressed: () => _abrir(
                      context,
                      _ResumoAuditoria(
                        api: widget.api,
                        porAcao: porAcao,
                        periodo: _periodo,
                        modulo: porAcao ? _moduloFiltro : null,
                      ),
                    ),
                    child: Text(
                      porAcao ? 'Eventos por ação' : 'Eventos por módulo',
                    ),
                  ),
              ],
            ),
          ] else ...[
            SwitchListTile(
              title: const Text('Incluir inativos'),
              value: _inativos,
              onChanged: (valor) => setState(() => _inativos = valor),
            ),
            if (_modulo == _Modulo.permissoes && widget.rota == null)
              _FiltroModulo(
                alterar: (modulo) => setState(() => _moduloFiltro = modulo),
                limite: 60,
              ),
          ],
          if (widget.rota == null)
            ..._botoesGestao(
              context,
              widget.api,
              widget.codigos,
              'lista-${_modulo.rota}',
              () => setState(() => _versaoAcoes++),
            ),
          const SizedBox(height: 10),
        ],
        montar: (itens) => Column(
          children: [
            for (final item in itens)
              Card(
                child: ListTile(
                  leading: Icon(_modulo.icone, color: ciano),
                  title: Text(_modulo.nome(item)),
                  subtitle: Text(_modulo.subtitulo(context, item) ?? ''),
                  trailing: const Icon(Icons.chevron_right_rounded),
                  onTap: () => _abrir(
                    context,
                    _DetalheAdministrativo(
                      api: widget.api,
                      modulo: _modulo,
                      codigos: widget.codigos,
                      id: "${item[_modulo.id]}",
                    ),
                  ),
                ),
              ),
          ],
        ),
      ),
    );
  }
}

class _DetalheAdministrativo extends StatefulWidget {
  const _DetalheAdministrativo({
    required this.api,
    required this.modulo,
    required this.id,
    required this.codigos,
  });
  final ParallelMeApi api;
  final _Modulo modulo;
  final String id;
  final Set<String> codigos;

  @override
  State<_DetalheAdministrativo> createState() => _DetalheAdministrativoState();
}

class _DetalheAdministrativoState extends State<_DetalheAdministrativo> {
  String get _rota =>
      '$_base/${widget.modulo.rota}/${Uri.encodeComponent(widget.id)}';
  late Future<Dados> _dados = widget.api.obter(_rota);

  @override
  Widget build(BuildContext context) => Scaffold(
    appBar: AppBar(title: Text(widget.modulo.detalhe)),
    body: Leitura(
      futuro: _dados,
      recarregar: () => setState(() => _dados = widget.api.obter(_rota)),
      montar: (item) {
        final modulo = widget.modulo;
        final codigos = widget.codigos;
        final campos = switch (modulo) {
          _Modulo.perfis => {
            'Identificador': item['perfilId'],
            'Código': item['codigo'],
            'Descrição': item['descricao'],
            'Tipo': item['sistema'] == true
                ? 'Perfil do sistema'
                : 'Perfil personalizado',
          },
          _Modulo.permissoes => {
            'Identificador': item['permissaoId'],
            'Código': item['codigo'],
            'Módulo': item['modulo'],
            'Descrição': item['descricao'],
          },
          _Modulo.administradores => {
            'ID do usuário': item['usuarioId'],
            'Concessão': horarioFormatado(
              context,
              item['dataConcessao'] as String,
            ),
            if (item['dataRevogacao'] case final String data)
              'Revogação': horarioFormatado(context, data),
          },
          _Modulo.auditoria => {
            'Identificador do evento': item['eventoId'],
            'Operador': item['operadorUsuarioId'],
            'Entidade': item['entidade'],
            'ID da entidade': item['entidadeId'],
          },
        };
        return ColunaCentral(
          largura: 820,
          children: [
            PainelCosmos(
              child: Column(
                crossAxisAlignment: CrossAxisAlignment.start,
                children: [
                  Text(
                    modulo.nome(item),
                    style: Theme.of(context).textTheme.headlineSmall,
                  ),
                  Text(modulo.subtitulo(context, item) ?? ''),
                  const Divider(),
                  for (final campo in campos.entries)
                    if (campo.value != null)
                      Padding(
                        padding: const EdgeInsets.only(bottom: 6),
                        child: SelectableText('${campo.key} · ${campo.value}'),
                      ),
                ],
              ),
            ),
            ..._botoesGestao(
              context,
              widget.api,
              codigos,
              'detalhe-${modulo.rota}',
              () => setState(() => _dados = widget.api.obter(_rota)),
              item: item,
              id: widget.id,
            ),
            if (modulo == _Modulo.perfis) ...[
              const SizedBox(height: 12),
              Text(
                'Permissões vinculadas',
                style: Theme.of(context).textTheme.titleMedium,
              ),
              _CartoesPermissoes(itens: lista(item['permissoes'])),
              if (_Modulo.administradores.permitido(codigos))
                _atalho(
                  'Administradores do perfil',
                  Icons.group_outlined,
                  () => _abrir(
                    context,
                    _CatalogoAdministrativo(
                      api: widget.api,
                      modulo: _Modulo.administradores,
                      codigos: codigos,
                      rota: '$_rota/administradores',
                      titulo: 'Administradores do perfil',
                    ),
                  ),
                ),
            ],
            if (modulo == _Modulo.permissoes &&
                _Modulo.perfis.permitido(codigos))
              _atalho(
                'Perfis com esta permissão',
                Icons.badge_outlined,
                () => _abrir(
                  context,
                  _CatalogoAdministrativo(
                    api: widget.api,
                    modulo: _Modulo.perfis,
                    codigos: codigos,
                    rota: '$_rota/perfis',
                    titulo: 'Perfis com esta permissão',
                  ),
                ),
              ),
            if (modulo == _Modulo.administradores) ...[
              const SizedBox(height: 12),
              Text(
                'Perfis vinculados',
                style: Theme.of(context).textTheme.titleMedium,
              ),
              for (final perfil in lista(item['perfis']))
                Card(
                  child: ListTile(
                    title: Text(perfil['nome'] as String),
                    subtitle: Text(
                      perfil['ativo'] == true ? 'Ativo' : 'Inativo',
                    ),
                    onTap: !_Modulo.perfis.permitido(codigos)
                        ? null
                        : () => _abrir(
                            context,
                            _DetalheAdministrativo(
                              api: widget.api,
                              modulo: _Modulo.perfis,
                              id: perfil['perfilId'] as String,
                              codigos: codigos,
                            ),
                          ),
                  ),
                ),
              if (_Modulo.permissoes.permitido(codigos))
                _atalho(
                  'Permissões efetivas',
                  Icons.key_outlined,
                  () => _abrir(
                    context,
                    _PermissoesEfetivas(
                      api: widget.api,
                      rota: '$_rota/permissoes',
                    ),
                  ),
                ),
            ],
          ],
        );
      },
    ),
  );
}

class _PermissoesEfetivas extends StatefulWidget {
  const _PermissoesEfetivas({required this.api, this.rota});
  final ParallelMeApi api;
  final String? rota;

  @override
  State<_PermissoesEfetivas> createState() => _PermissoesEfetivasState();
}

class _PermissoesEfetivasState extends State<_PermissoesEfetivas> {
  late Future<List<Dados>> _dados = _carregar();
  String _termo = '';
  Future<List<Dados>> _carregar() => widget.api.listar(widget.rota ?? _acesso);

  @override
  Widget build(BuildContext context) => Scaffold(
    appBar: AppBar(
      title: Text(
        widget.rota == null
            ? 'Minhas permissões'
            : 'Permissões do administrador',
      ),
    ),
    body: Leitura(
      futuro: _dados,
      recarregar: () => setState(() => _dados = _carregar()),
      montar: (itens) => ColunaCentral(
        largura: 800,
        children: [
          TextField(
            onChanged: (texto) =>
                setState(() => _termo = texto.trim().toLowerCase()),
            decoration: const InputDecoration(
              labelText: 'Filtrar por nome, código ou módulo',
              prefixIcon: Icon(Icons.search),
            ),
          ),
          const SizedBox(height: 12),
          _CartoesPermissoes(
            itens: itens
                .where(
                  (item) =>
                      "${item['nome']} ${item['codigo']} ${item['modulo']}"
                          .toLowerCase()
                          .contains(_termo),
                )
                .toList(),
          ),
        ],
      ),
    ),
  );
}

class _CartoesPermissoes extends StatelessWidget {
  const _CartoesPermissoes({required this.itens});
  final List<Dados> itens;

  @override
  Widget build(BuildContext context) => Column(
    children: [
      if (itens.isEmpty) const Aviso('Nenhuma permissão encontrada.'),
      for (final item in itens)
        Card(
          child: ListTile(
            title: Text(item['nome'] as String),
            subtitle: Text(
              "${item['codigo']} · ${item['modulo']}${item['ativa'] == false ? ' · Inativa' : ''}",
            ),
          ),
        ),
    ],
  );
}

class _ResumoAuditoria extends StatefulWidget {
  const _ResumoAuditoria({
    required this.api,
    required this.porAcao,
    this.periodo,
    this.modulo,
  });
  final ParallelMeApi api;
  final bool porAcao;
  final DateTimeRange? periodo;
  final String? modulo;

  @override
  State<_ResumoAuditoria> createState() => _ResumoAuditoriaState();
}

class _ResumoAuditoriaState extends State<_ResumoAuditoria> {
  late DateTimeRange? _periodo = widget.periodo;
  late String? _modulo = widget.modulo;

  Future<void> _filtrar() async {
    final periodo = await _escolherPeriodo(context, _periodo);
    if (mounted && periodo != null) setState(() => _periodo = periodo);
  }

  @override
  Widget build(BuildContext context) {
    final rota = Uri(
      path: '$_base/auditoria/resumo/${widget.porAcao ? 'acoes' : 'modulos'}',
      queryParameters: {
        ..._parametrosPeriodo(_periodo),
        if (widget.porAcao && _modulo != null) 'modulo': _modulo!,
      },
    ).toString();
    return Scaffold(
      appBar: AppBar(
        title: Text(widget.porAcao ? 'Eventos por ação' : 'Eventos por módulo'),
      ),
      body: ListaPaginada(
        api: widget.api,
        rota: rota,
        vazia: 'Nenhum evento no recorte selecionado.',
        cabecalho: [
          _FiltroPeriodo(
            periodo: _periodo,
            escolher: _filtrar,
            limpar: () => setState(() => _periodo = null),
          ),
          if (widget.porAcao)
            _FiltroModulo(
              inicial: widget.modulo,
              alterar: (modulo) => setState(() => _modulo = modulo),
            ),
        ],
        montar: (itens) => Column(
          children: [
            for (final item in itens)
              Card(
                child: ListTile(
                  leading: const Icon(Icons.bar_chart_rounded, color: ciano),
                  title: Text(item['chave'] as String),
                  trailing: Text(
                    MaterialLocalizations.of(
                      context,
                    ).formatDecimal(item['total'] as int),
                  ),
                ),
              ),
          ],
        ),
      ),
    );
  }
}

Map<String, String> _parametrosPeriodo(DateTimeRange? periodo) => {
  if (periodo != null) ...{
    'de': periodo.start.toIso8601String().split('T').first,
    'ate': periodo.end.toIso8601String().split('T').first,
  },
};

Future<DateTimeRange?> _escolherPeriodo(
  BuildContext context,
  DateTimeRange? periodo,
) => showDateRangePicker(
  context: context,
  firstDate: DateTime(1),
  lastDate: DateTime.now(),
  initialDateRange: periodo,
);

class _FiltroPeriodo extends StatelessWidget {
  const _FiltroPeriodo({
    required this.periodo,
    required this.escolher,
    required this.limpar,
  });
  final DateTimeRange? periodo;
  final VoidCallback escolher;
  final VoidCallback limpar;

  @override
  Widget build(BuildContext context) {
    final intervalo = periodo;
    final formato = MaterialLocalizations.of(context);
    return Wrap(
      spacing: 8,
      runSpacing: 8,
      children: [
        OutlinedButton.icon(
          onPressed: escolher,
          icon: const Icon(Icons.date_range_outlined),
          label: Text(
            intervalo == null
                ? 'Filtrar por período'
                : '${formato.formatCompactDate(intervalo.start)} a ${formato.formatCompactDate(intervalo.end)}',
          ),
        ),
        if (intervalo != null)
          TextButton(onPressed: limpar, child: const Text('Limpar período')),
      ],
    );
  }
}

class _FiltroModulo extends StatelessWidget {
  const _FiltroModulo({required this.alterar, this.inicial, this.limite = 80});
  final ValueChanged<String?> alterar;
  final String? inicial;
  final int limite;

  @override
  Widget build(BuildContext context) => Padding(
    padding: const EdgeInsets.symmetric(vertical: 10),
    child: TextFormField(
      initialValue: inicial,
      maxLength: limite,
      textInputAction: TextInputAction.search,
      decoration: const InputDecoration(
        labelText: 'Módulo',
        hintText: 'Digite o módulo e pressione Enter',
      ),
      onFieldSubmitted: (texto) {
        final termo = texto.trim();
        alterar(termo.isEmpty ? null : termo);
      },
    ),
  );
}
