import 'package:flutter/material.dart';

import '../api/parallelme_api.dart';
import 'cosmos.dart';
import 'fuso_conta.dart';
import 'preferencias_visuais.dart';

const classificacoesNarrativas = {
  1: 'Fato informado',
  2: 'Decisão simulada',
  3: 'Consequência hipotética',
  4: 'Possibilidade estimada',
  5: 'Ficção narrativa',
};

const verdeMissao = Color(0xFF2EF2A7);
const ambarMissao = Color(0xFFFFB84D);

String prazoFormatado(BuildContext context, String dia) =>
    dataPreferida(context, DateTime.parse(dia));

String horarioFormatado(BuildContext context, String data) {
  final instante = DateTime.parse(data);
  // Revisões em datetime2 chegam em UTC, sem deslocamento no JSON.
  final local = noFusoPreferido(
    context,
    instante.isUtc ? instante : DateTime.parse('${data}Z'),
  );
  return '${dataPreferida(context, local)} · '
      '${horaPreferida(context, TimeOfDay.fromDateTime(local))}';
}

Future<DateTime?> escolherPrazo(
  BuildContext context,
  DateTime? atual, {
  String ajuda = 'Selecione o prazo',
}) => showDatePicker(
  context: context,
  initialDate: atual ?? DateTime.now(),
  firstDate: DateTime(1),
  lastDate: DateTime(9999, 12, 31),
  helpText: ajuda,
);

Future<bool> confirmarAcao(
  BuildContext context,
  String titulo,
  String mensagem,
  String acao,
) async =>
    await showDialog<bool>(
      context: context,
      builder: (context) => AlertDialog(
        title: Text(titulo),
        content: Text(mensagem),
        actions: [
          TextButton(
            onPressed: () => Navigator.pop(context, false),
            child: const Text('Voltar'),
          ),
          FilledButton(
            onPressed: () => Navigator.pop(context, true),
            child: Text(acao),
          ),
        ],
      ),
    ) ==
    true;

class PrazoCampo extends StatelessWidget {
  const PrazoCampo({super.key, required this.valor, required this.alterar});
  final DateTime? valor;
  final ValueChanged<DateTime?>? alterar;

  @override
  Widget build(BuildContext context) {
    final dia = valor;
    final atualizar = alterar;
    return ListTile(
      contentPadding: EdgeInsets.zero,
      leading: const Icon(Icons.event_outlined),
      title: Text(
        dia == null ? 'Prazo (opcional)' : dataPreferida(context, dia),
      ),
      onTap: atualizar == null
          ? null
          : () async {
              final escolhido = await escolherPrazo(context, dia);
              if (escolhido != null && context.mounted) atualizar(escolhido);
            },
      trailing: dia == null || atualizar == null
          ? null
          : IconButton(
              tooltip: 'Remover prazo',
              onPressed: () => atualizar(null),
              icon: const Icon(Icons.close_rounded),
            ),
    );
  }
}

enum TipoDecisao {
  bifurcacao(
    'Bifurcação',
    'Qual decisão você quer explorar?',
    'decisao',
    'bifurcacaoId',
  ),
  alternativa(
    'Alternativa',
    'Consequência possível',
    'consequencia',
    'alternativaId',
  ),
  missao('Missão', 'Ação que você vai realizar', 'acaoPlanejada', 'missaoId');

  const TipoDecisao(this.nome, this.pergunta, this.campo, this.id);

  final String nome;
  final String pergunta;
  final String campo;
  final String id;
}

class EditorDecisaoTela extends StatefulWidget {
  const EditorDecisaoTela({
    super.key,
    required this.api,
    required this.rota,
    required this.tipo,
    this.atual,
    this.origem,
  });

  final ParallelMeApi api;
  final String rota;
  final TipoDecisao tipo;
  final Dados? atual;
  final Dados? origem;

  @override
  State<EditorDecisaoTela> createState() => _EditorDecisaoTelaState();
}

class _EditorDecisaoTelaState extends State<EditorDecisaoTela> {
  final _form = GlobalKey<FormState>();
  late final _titulo = TextEditingController(
    text: widget.atual?['titulo'] as String?,
  );
  late final _texto = TextEditingController(
    text: widget.atual?[widget.tipo.campo] as String?,
  );
  late DateTime? _prazo = DateTime.tryParse(
    widget.atual?['prazo'] as String? ?? '',
  );
  late int? _classificacao = widget.atual?['classificacao'] as int?;
  bool _salvando = false;
  String? _erro;

  @override
  void dispose() {
    _titulo.dispose();
    _texto.dispose();
    super.dispose();
  }

  Future<void> _salvar() async {
    if (_salvando || !_form.currentState!.validate()) return;
    final confirmou = await revisarAcao(
      context,
      titulo: 'Revisar ${widget.tipo.nome.toLowerCase()}',
      item: _titulo.text.trim(),
      efeito:
          'Os dados serão salvos no fluxo de ${widget.tipo.nome.toLowerCase()}.',
      confirmar: 'Salvar',
      icone: Icons.edit_note_rounded,
      dados: [
        ('Descrição', _texto.text.trim()),
        if (widget.tipo == TipoDecisao.alternativa && _classificacao != null)
          ('Classificação', classificacoesNarrativas[_classificacao]!),
        if (widget.tipo == TipoDecisao.missao && _prazo != null)
          ('Prazo', dataPreferida(context, _prazo!)),
      ],
    );
    if (!confirmou || !mounted || _salvando) return;
    setState(() {
      _salvando = true;
      _erro = null;
    });
    try {
      final editando = widget.atual != null;
      final resultado = await widget.api
          .gravar(editando ? 'PUT' : 'POST', widget.rota, {
            'titulo': _titulo.text.trim(),
            widget.tipo.campo: _texto.text.trim(),
            if (widget.tipo == TipoDecisao.alternativa)
              'classificacao': _classificacao,
            if (widget.tipo == TipoDecisao.missao)
              'prazo': _prazo == null ? null : diaIso(_prazo!),
            if (widget.origem != null)
              'alternativaOrigemId': widget.origem!['alternativaId'],
            if (editando) 'versaoRegistro': widget.atual!['versaoRegistro'],
          });
      final id = editando
          ? widget.atual![widget.tipo.id] as String
          : objeto(resultado)[widget.tipo.id] as String;
      if (mounted) Navigator.of(context).pop(id);
    } catch (erro) {
      if (mounted)
        setState(() {
          _salvando = false;
          _erro = erroVisivel(erro);
        });
    }
  }

  @override
  Widget build(BuildContext context) {
    final rotulo = widget.atual == null
        ? 'Nova ${widget.tipo.nome.toLowerCase()}'
        : 'Editar ${widget.tipo.nome.toLowerCase()}';
    return Scaffold(
      appBar: AppBar(title: Text(rotulo)),
      body: Form(
        key: _form,
        child: ColunaCentral(
          largura: 730,
          children: [
            if (widget.origem != null) ...[
              Aviso(
                'Origem da missão: ${widget.origem!['titulo']}. Planeje uma ação que você pode realizar na vida real.',
              ),
              const SizedBox(height: 14),
            ],
            TextFormField(
              controller: _titulo,
              enabled: !_salvando,
              validator: obrigatorio,
              maxLength: 200,
              decoration: const InputDecoration(labelText: 'Título'),
            ),
            const SizedBox(height: 10),
            TextFormField(
              controller: _texto,
              enabled: !_salvando,
              validator: obrigatorio,
              maxLength: 4000,
              minLines: 4,
              maxLines: 9,
              decoration: InputDecoration(labelText: widget.tipo.pergunta),
            ),
            const SizedBox(height: 10),
            if (widget.tipo == TipoDecisao.alternativa)
              DropdownButtonFormField<int>(
                initialValue: _classificacao,
                isExpanded: true,
                decoration: const InputDecoration(labelText: 'Classificação'),
                items: [
                  for (final item in classificacoesNarrativas.entries.skip(2))
                    DropdownMenuItem(value: item.key, child: Text(item.value)),
                ],
                validator: (valor) =>
                    valor == null ? 'Escolha uma classificação.' : null,
                onChanged: _salvando ? null : (valor) => _classificacao = valor,
              ),
            if (widget.tipo == TipoDecisao.missao)
              PrazoCampo(
                valor: _prazo,
                alterar: _salvando
                    ? null
                    : (valor) => setState(() => _prazo = valor),
              ),
            const SizedBox(height: 16),
            if (_erro != null) ...[
              Aviso(_erro!, erro: true),
              const SizedBox(height: 12),
            ],
            AcaoPrincipal('Salvar', ocupado: _salvando, acao: _salvar),
          ],
        ),
      ),
    );
  }
}

Future<bool> revisarAcao(
  BuildContext context, {
  required String titulo,
  required String item,
  required String efeito,
  required String confirmar,
  required IconData icone,
  List<(String, String)> dados = const [],
  Widget? complemento,
}) async =>
    await Navigator.of(context).push<bool>(
      MaterialPageRoute(
        builder: (_) => _RevisaoAcaoTela(
          titulo: titulo,
          item: item,
          efeito: efeito,
          confirmar: confirmar,
          icone: icone,
          dados: dados,
          complemento: complemento,
        ),
      ),
    ) ==
    true;

class _RevisaoAcaoTela extends StatelessWidget {
  const _RevisaoAcaoTela({
    required this.titulo,
    required this.item,
    required this.efeito,
    required this.confirmar,
    required this.icone,
    required this.dados,
    required this.complemento,
  });

  final String titulo;
  final String item;
  final String efeito;
  final String confirmar;
  final IconData icone;
  final List<(String, String)> dados;
  final Widget? complemento;

  @override
  Widget build(BuildContext context) {
    final tema = Theme.of(context);
    return Scaffold(
      appBar: AppBar(title: Text(titulo)),
      body: ColunaCentral(
        largura: 720,
        children: [
          PainelCosmos(
            child: Column(
              crossAxisAlignment: CrossAxisAlignment.start,
              children: [
                Icon(icone, size: 34, color: tema.colorScheme.primary),
                const SizedBox(height: 12),
                Text(item, style: tema.textTheme.headlineSmall),
                for (final (rotulo, valor) in dados)
                  Padding(
                    padding: const EdgeInsets.only(top: 12),
                    child: Column(
                      crossAxisAlignment: CrossAxisAlignment.start,
                      children: [
                        Text(rotulo, style: tema.textTheme.labelLarge),
                        const SizedBox(height: 3),
                        SelectableText(valor),
                      ],
                    ),
                  ),
              ],
            ),
          ),
          if (complemento case final Widget conteudo) ...[
            const SizedBox(height: 12),
            PainelCosmos(child: conteudo),
          ],
          const SizedBox(height: 14),
          Aviso(efeito),
          const SizedBox(height: 16),
          Wrap(
            spacing: 12,
            runSpacing: 8,
            children: [
              FilledButton(
                onPressed: () => Navigator.of(context).pop(true),
                child: Text(confirmar),
              ),
              TextButton(
                onPressed: () => Navigator.of(context).pop(false),
                child: const Text('Voltar'),
              ),
            ],
          ),
        ],
      ),
    );
  }
}
