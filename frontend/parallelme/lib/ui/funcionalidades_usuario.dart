import 'package:file_saver/file_saver.dart';
import 'package:flutter/foundation.dart';
import 'package:flutter/material.dart';

import '../api/parallelme_api.dart';
import 'cosmos.dart';
import 'decisoes_ui.dart';

part 'canais_usuario.dart';
part 'compartilhamentos_usuario.dart';
part 'conta_suporte_usuario.dart';

typedef _AcaoUsuario = Future<void> Function();

Future<T?> _abrirTela<T>(BuildContext context, Widget tela) =>
    Navigator.of(context).push<T>(MaterialPageRoute(builder: (_) => tela));

Widget _entrada(
  String titulo,
  IconData icone,
  VoidCallback abrir, {
  String? subtitulo,
}) => Card(
  child: ListTile(
    leading: Icon(icone, color: ciano),
    title: Text(titulo),
    subtitle: subtitulo == null ? null : Text(subtitulo),
    trailing: const Icon(Icons.chevron_right_rounded),
    onTap: abrir,
  ),
);

Widget _campos(
  BuildContext context,
  Dados dados,
  Map<String, String> rotulos,
) => Column(
  crossAxisAlignment: CrossAxisAlignment.start,
  children: [
    for (final campo in rotulos.entries)
      if (dados[campo.key] case final Object valor)
        Padding(
          padding: const EdgeInsets.only(bottom: 6),
          child: SelectableText('${campo.value} · ${_exibir(context, valor)}'),
        ),
  ],
);

String _exibir(BuildContext context, Object valor) => switch (valor) {
  bool ativo => ativo ? 'Sim' : 'Não',
  int numero => MaterialLocalizations.of(context).formatDecimal(numero),
  String data
      when RegExp(r'^\d{4}-\d{2}-\d{2}T').hasMatch(data) &&
          DateTime.tryParse(data) != null =>
    horarioFormatado(context, data),
  _ => valor.toString(),
};

class _ConsultaUsuario extends StatefulWidget {
  const _ConsultaUsuario({
    required this.api,
    required this.rota,
    required this.titulo,
    required this.montar,
    this.listaSimples = false,
  });
  final ParallelMeApi api;
  final String rota;
  final String titulo;
  final bool listaSimples;
  final List<Widget> Function(BuildContext, Object?, _AcaoUsuario) montar;

  @override
  State<_ConsultaUsuario> createState() => _ConsultaUsuarioState();
}

class _ConsultaUsuarioState extends State<_ConsultaUsuario> {
  late Future<Object?> _dados = widget.api.consultar(widget.rota);

  Future<void> _atualizar() async {
    if (mounted) setState(() => _dados = widget.api.consultar(widget.rota));
  }

  @override
  Widget build(BuildContext context) => Scaffold(
    appBar: AppBar(
      title: Text(widget.titulo),
      actions: [
        IconButton(
          onPressed: _atualizar,
          tooltip: 'Atualizar',
          icon: const Icon(Icons.refresh_rounded),
        ),
      ],
    ),
    body: Leitura<Object?>(
      futuro: _dados,
      recarregar: _atualizar,
      montar: (dados) => ColunaCentral(
        largura: 820,
        children: [
          if (widget.listaSimples && lista(dados).isEmpty)
            const Aviso('Nenhum registro encontrado.'),
          ...widget.montar(context, dados, _atualizar),
        ],
      ),
    ),
  );
}

class _ListaUsuario extends StatefulWidget {
  const _ListaUsuario({
    required this.api,
    required this.rota,
    required this.titulo,
    required this.montar,
    this.filtro,
    this.rotuloFiltro,
    this.cabecalho,
  });
  final ParallelMeApi api;
  final String rota;
  final String titulo;
  final String? filtro;
  final String? rotuloFiltro;
  final Widget? cabecalho;
  final Widget Function(BuildContext, Dados, VoidCallback) montar;

  @override
  State<_ListaUsuario> createState() => _ListaUsuarioState();
}

class _ListaUsuarioState extends State<_ListaUsuario> {
  bool _filtra = false;
  int _versao = 0;

  void _atualizar() => setState(() => _versao++);

  @override
  Widget build(BuildContext context) {
    final rota = Uri.parse(widget.rota);
    return Scaffold(
      appBar: AppBar(
        title: Text(widget.titulo),
        actions: [
          IconButton(
            onPressed: _atualizar,
            tooltip: 'Atualizar',
            icon: const Icon(Icons.refresh_rounded),
          ),
        ],
      ),
      body: ListaPaginada(
        api: widget.api,
        rota: rota
            .replace(
              queryParameters: {
                ...rota.queryParameters,
                if (widget.filtro case final String filtro) filtro: '$_filtra',
              },
            )
            .toString(),
        versao: _versao,
        vazia: 'Nenhum registro encontrado.',
        cabecalho: [
          if (widget.filtro != null)
            SwitchListTile(
              title: Text(widget.rotuloFiltro!),
              value: _filtra,
              onChanged: (valor) => setState(() => _filtra = valor),
            ),
          if (widget.cabecalho case final Widget cabecalho) cabecalho,
        ],
        montar: (itens) => Column(
          crossAxisAlignment: CrossAxisAlignment.stretch,
          children: [
            for (final item in itens) widget.montar(context, item, _atualizar),
          ],
        ),
      ),
    );
  }
}

class _BotaoUsuario extends StatefulWidget {
  const _BotaoUsuario(this.titulo, this.acao, {this.confirmar});
  final String titulo;
  final _AcaoUsuario acao;
  final String? confirmar;

  @override
  State<_BotaoUsuario> createState() => _BotaoUsuarioState();
}

class _BotaoUsuarioState extends State<_BotaoUsuario> {
  bool _ocupado = false;

  Future<void> _executar() async {
    if (_ocupado) return;
    setState(() => _ocupado = true);
    try {
      final confirmar = widget.confirmar;
      if (confirmar != null &&
          !await confirmarAcao(context, widget.titulo, confirmar, 'Confirmar'))
        return;
      if (!mounted) return;
      await widget.acao();
    } catch (erro) {
      if (mounted)
        ScaffoldMessenger.of(
          context,
        ).showSnackBar(SnackBar(content: Text(erroVisivel(erro))));
    } finally {
      if (mounted) setState(() => _ocupado = false);
    }
  }

  @override
  Widget build(BuildContext context) => OutlinedButton(
    onPressed: _ocupado ? null : _executar,
    child: Text(_ocupado ? 'Aguarde…' : widget.titulo),
  );
}
