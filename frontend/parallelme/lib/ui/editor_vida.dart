import 'package:flutter/material.dart';

import '../api/parallelme_api.dart';
import '../api/uuid.dart';
import 'categorias_realidades.dart';
import 'cosmos.dart';
import 'finalizacao_fluxo.dart';
import 'decisoes_ui.dart';

const _coresVida = {
  '#41C4FF': 'Ciano',
  '#B871FF': 'Violeta',
  '#2EF2A7': 'Esmeralda',
  '#FFB84D': 'Âmbar',
  '#FF7BA7': 'Rosa',
};

const _iconesVida = {
  'orbita': (Icons.blur_circular_rounded, 'Órbita'),
  'casa': (Icons.home_outlined, 'Casa'),
  'trabalho': (Icons.work_outline_rounded, 'Trabalho'),
  'estudo': (Icons.school_outlined, 'Estudo'),
  'natureza': (Icons.park_outlined, 'Natureza'),
  'estrela': (Icons.star_outline_rounded, 'Estrela'),
};

Color corVida(Object? codigo, {Color padrao = ciano}) {
  if (codigo is! String || !RegExp(r'^#[A-Fa-f0-9]{6}$').hasMatch(codigo))
    return padrao;
  final cor = Color(0xFF000000 | int.parse(codigo.substring(1), radix: 16));
  return cor.computeLuminance() < .18
      ? Color.lerp(cor, Colors.white, .4)!
      : cor;
}

IconData iconeVida(Object? codigo) =>
    _iconesVida[codigo]?.$1 ?? Icons.blur_circular_rounded;

class EditorVidaTela extends StatefulWidget {
  const EditorVidaTela({
    super.key,
    required this.api,
    this.vida,
    this.nomeSugerido,
    this.descricaoSugerida,
    this.alternativaOrigemId,
  });

  final ParallelMeApi api;
  final Dados? vida;
  final String? nomeSugerido;
  final String? descricaoSugerida;
  final String? alternativaOrigemId;

  @override
  State<EditorVidaTela> createState() => _EditorVidaTelaState();
}

class _EditorVidaTelaState extends State<EditorVidaTela> {
  static const _rotaCategorias = 'api/vidas/categorias';
  final _form = GlobalKey<FormState>();
  late final _operacaoOrigemId = novoUuid();
  late final _nome = TextEditingController(
    text: widget.vida?['nome'] as String? ?? widget.nomeSugerido,
  );
  late final _descricao = TextEditingController(
    text: widget.vida?['descricao'] as String? ?? widget.descricaoSugerida,
  );
  late Future<List<Dados>> _categorias = widget.api.listar(_rotaCategorias);
  late final Dados? _categoriaAtual = widget.vida?['categoria'] as Dados?;
  late String? _categoria = _categoriaAtual?['categoriaVidaId'] as String?;
  late String? _cor = widget.vida?['cor'] as String?;
  late String? _icone = widget.vida?['icone'] as String?;
  String? _erro;
  bool _ocupado = false;

  @override
  void dispose() {
    _nome.dispose();
    _descricao.dispose();
    super.dispose();
  }

  Future<void> _salvar() async {
    if (_ocupado || !_form.currentState!.validate()) return;
    final nome = _nome.text.trim();
    final descricao = _descricao.text.trim();
    final confirmou = await revisarAcao(
      context,
      titulo: widget.vida == null
          ? 'Revisar nova realidade'
          : 'Revisar identidade da realidade',
      item: nome,
      efeito: 'A identidade será usada para identificar esta realidade no Multiverso.',
      confirmar: 'Salvar realidade',
      icone: iconeVida(_icone),
      dados: [
        if (widget.vida?['nome'] case final String anterior
            when anterior != nome)
          ('Nome atual', anterior),
        if (descricao.isNotEmpty) ('Descrição', descricao),
        if (_coresVida[_cor] case final String cor) ('Cor do portal', cor),
      ],
    );
    if (!confirmou || !mounted || _ocupado) return;
    setState(() {
      _ocupado = true;
      _erro = null;
    });
    try {
      final vida = widget.vida;
      final dados = objeto(
        await widget.api.gravar(
          vida == null ? 'POST' : 'PUT',
          vida == null ? 'api/vidas' : 'api/vidas/${vida['vidaId']}',
          {
            'nome': nome,
            'descricao': descricao,
            'categoriaVidaId': _categoria,
            'icone': _icone,
            'cor': _cor,
            if (vida != null) 'versaoRegistro': vida['versaoRegistro'],
            if (vida == null && widget.alternativaOrigemId != null) ...{
              'alternativaOrigemId': widget.alternativaOrigemId,
              'operacaoOrigemId': _operacaoOrigemId,
            },
          },
        ),
      );
      final id = dados['vidaId'] as String;
      if (mounted && vida == null) {
        await mostrarFinalizacaoFluxo(
          context,
          titulo: 'Realidade criada',
          resumo: 'Sua realidade está disponível no Multiverso.',
          voltar: 'Continuar',
          detalhes: [('Realidade', nome)],
        );
      }
      if (mounted) Navigator.of(context).pop(id);
    } catch (erro) {
      if (mounted)
        setState(() {
          _ocupado = false;
          _erro = erroVisivel(erro);
        });
    }
  }

  @override
  Widget build(BuildContext context) => Scaffold(
    appBar: AppBar(
      title: Text(widget.vida == null ? 'Nova realidade' : 'Editar realidade'),
    ),
    body: Form(
      key: _form,
      child: ColunaCentral(
        largura: 680,
        children: [
          PainelCosmos(
            child: Row(
              children: [
                Icon(iconeVida(_icone), color: corVida(_cor), size: 35),
                const SizedBox(width: 16),
                Expanded(
                  child: ValueListenableBuilder(
                    valueListenable: _nome,
                    builder: (context, valor, _) => Text(
                      valor.text.trim().isEmpty
                          ? 'Sua realidade'
                          : valor.text.trim(),
                      style: Theme.of(context).textTheme.titleLarge,
                      maxLines: 2,
                      overflow: TextOverflow.ellipsis,
                    ),
                  ),
                ),
              ],
            ),
          ),
          const SizedBox(height: 16),
          TextFormField(
            controller: _nome,
            maxLength: 120,
            enabled: !_ocupado,
            validator: obrigatorio,
            decoration: const InputDecoration(labelText: 'Nome da realidade'),
          ),
          const SizedBox(height: 12),
          TextFormField(
            controller: _descricao,
            maxLength: 1000,
            minLines: 2,
            maxLines: 6,
            enabled: !_ocupado,
            decoration: const InputDecoration(
              labelText: 'Descrição (opcional)',
            ),
          ),
          const SizedBox(height: 12),
          _campoCategoria(),
          TextButton.icon(
            onPressed: () async {
              await Navigator.of(context).push<void>(
                MaterialPageRoute(
                  builder: (_) => CategoriasRealidadesTela(api: widget.api),
                ),
              );
              if (mounted)
                setState(
                  () => _categorias = widget.api.listar(_rotaCategorias),
                );
            },
            icon: const Icon(Icons.category_outlined),
            label: const Text('Gerenciar categorias'),
          ),
          const SizedBox(height: 16),
          Text('Cor', style: Theme.of(context).textTheme.titleMedium),
          const SizedBox(height: 8),
          Wrap(
            spacing: 8,
            runSpacing: 8,
            children: [
              ChoiceChip(
                label: const Text('Padrão'),
                selected: _cor == null,
                onSelected: _ocupado
                    ? null
                    : (_) => setState(() => _cor = null),
              ),
              for (final cor in _coresVida.entries)
                ChoiceChip(
                  avatar: Icon(Icons.circle, color: corVida(cor.key), size: 16),
                  label: Text(cor.value),
                  selected: _cor == cor.key,
                  onSelected: _ocupado
                      ? null
                      : (_) => setState(() => _cor = cor.key),
                ),
              if (_cor != null && !_coresVida.containsKey(_cor))
                Chip(
                  avatar: Icon(Icons.circle, color: corVida(_cor), size: 16),
                  label: const Text('Cor atual'),
                ),
            ],
          ),
          const SizedBox(height: 16),
          Text('Ícone', style: Theme.of(context).textTheme.titleMedium),
          const SizedBox(height: 8),
          Wrap(
            spacing: 8,
            runSpacing: 8,
            children: [
              ChoiceChip(
                label: const Text('Padrão'),
                selected: _icone == null,
                onSelected: _ocupado
                    ? null
                    : (_) => setState(() => _icone = null),
              ),
              for (final item in _iconesVida.entries)
                ChoiceChip(
                  avatar: Icon(item.value.$1, size: 18),
                  label: Text(item.value.$2),
                  selected: _icone == item.key,
                  onSelected: _ocupado
                      ? null
                      : (_) => setState(() => _icone = item.key),
                ),
              if (_icone != null && !_iconesVida.containsKey(_icone))
                const Chip(label: Text('Ícone atual')),
            ],
          ),
          const SizedBox(height: 18),
          if (_erro != null) ...[
            Aviso(_erro!, erro: true),
            const SizedBox(height: 12),
          ],
          AcaoPrincipal(
            widget.vida == null ? 'Criar realidade' : 'Salvar alterações',
            acao: _salvar,
            ocupado: _ocupado,
          ),
        ],
      ),
    ),
  );

  Widget _campoCategoria() => FutureBuilder(
    future: _categorias,
    builder: (context, estado) {
      if (estado.connectionState != ConnectionState.done)
        return const LinearProgressIndicator();
      if (!estado.hasData)
        return OutlinedButton.icon(
          onPressed: _ocupado
              ? null
              : () => setState(
                  () => _categorias = widget.api.listar(_rotaCategorias),
                ),
          icon: const Icon(Icons.refresh_rounded),
          label: const Text('Recarregar categorias'),
        );
      final categorias = estado.data!;
      final atual = _categoriaAtual;
      final idAtual = atual?['categoriaVidaId'] as String?;
      final indisponivel =
          idAtual != null &&
          !categorias.any((c) => c['categoriaVidaId'] == idAtual);
      return DropdownButtonFormField<String>(
        initialValue: _categoria ?? '',
        isExpanded: true,
        decoration: const InputDecoration(labelText: 'Categoria'),
        items: [
          const DropdownMenuItem(value: '', child: Text('Sem categoria')),
          if (indisponivel)
            DropdownMenuItem(
              value: idAtual,
              child: Text('${atual!['nome']} (atual)'),
            ),
          for (final item in categorias)
            DropdownMenuItem(
              value: item['categoriaVidaId'] as String,
              child: Text(item['nome'] as String),
            ),
        ],
        onChanged: _ocupado
            ? null
            : (valor) => _categoria = valor == '' ? null : valor,
      );
    },
  );
}
