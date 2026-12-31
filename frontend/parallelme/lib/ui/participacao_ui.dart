import 'package:flutter/material.dart';

import 'cosmos.dart';

enum PapelVida {
  proprietario(1, 'Proprietário', ciano),
  editor(2, 'Editor', violeta),
  leitor(3, 'Leitor', mutado);

  const PapelVida(this.codigo, this.nome, this.cor);

  final int codigo;
  final String nome;
  final Color cor;

  static PapelVida? de(Object? codigo) => switch (codigo) {
    1 => proprietario,
    2 => editor,
    3 => leitor,
    _ => null,
  };

  String get descricao => switch (this) {
    proprietario => 'Gerencia a realidade e seus acessos.',
    editor => 'Pode editar conteúdo compartilhado e usar as conversas com IA.',
    leitor => 'Pode consultar o conteúdo compartilhado com ele.',
  };
}

class SelecionarPapelVida extends StatelessWidget {
  const SelecionarPapelVida({
    super.key,
    required this.papel,
    required this.alterar,
  });

  final PapelVida papel;
  final ValueChanged<PapelVida>? alterar;

  @override
  Widget build(BuildContext context) => Column(
    crossAxisAlignment: CrossAxisAlignment.start,
    mainAxisSize: MainAxisSize.min,
    children: [
      Text(
        'Papel na realidade',
        style: Theme.of(context).textTheme.titleMedium,
      ),
      const SizedBox(height: 8),
      Wrap(
        spacing: 8,
        runSpacing: 6,
        children: [
          for (final opcao in [PapelVida.editor, PapelVida.leitor])
            ChoiceChip(
              label: Text(opcao.nome),
              selected: papel == opcao,
              onSelected: alterar == null ? null : (_) => alterar!(opcao),
            ),
        ],
      ),
      const SizedBox(height: 8),
      Text(
        papel.descricao,
        style: TextStyle(color: Theme.of(context).colorScheme.onSurfaceVariant),
      ),
    ],
  );
}

class StatusAcesso extends StatelessWidget {
  const StatusAcesso(this.rotulo, {super.key, this.cor = mutado});
  final String rotulo;
  final Color cor;

  @override
  Widget build(BuildContext context) => Chip(
    label: Text(rotulo, style: TextStyle(color: corEmSuperficie(context, cor))),
    side: BorderSide(color: cor.withValues(alpha: .45)),
  );
}
