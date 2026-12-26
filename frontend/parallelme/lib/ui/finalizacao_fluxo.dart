import 'package:flutter/material.dart';

import 'cosmos.dart';

Future<void> mostrarFinalizacaoFluxo(
  BuildContext context, {
  required String titulo,
  required String resumo,
  required String voltar,
  List<(String, String)> detalhes = const [],
}) async {
  await Navigator.of(context).push<void>(
    MaterialPageRoute(
      builder: (_) => _FinalizacaoFluxoTela(
        titulo: titulo,
        resumo: resumo,
        voltar: voltar,
        detalhes: detalhes,
      ),
    ),
  );
}

class _FinalizacaoFluxoTela extends StatelessWidget {
  const _FinalizacaoFluxoTela({
    required this.titulo,
    required this.resumo,
    required this.voltar,
    required this.detalhes,
  });

  final String titulo;
  final String resumo;
  final String voltar;
  final List<(String, String)> detalhes;

  @override
  Widget build(BuildContext context) {
    final tema = Theme.of(context);
    return Scaffold(
      appBar: AppBar(title: const Text('Resultado')),
      body: ColunaCentral(
        largura: 740,
        children: [
          PainelCosmos(
            child: Column(
              crossAxisAlignment: CrossAxisAlignment.start,
              children: [
                CircleAvatar(
                  radius: 27,
                  backgroundColor: tema.colorScheme.primaryContainer,
                  child: Icon(
                    Icons.check_rounded,
                    size: 30,
                    color: tema.colorScheme.onPrimaryContainer,
                  ),
                ),
                const SizedBox(height: 16),
                Semantics(
                  header: true,
                  child: Text(titulo, style: tema.textTheme.headlineSmall),
                ),
                const SizedBox(height: 10),
                Text(resumo, style: tema.textTheme.bodyLarge),
                if (detalhes.isNotEmpty) const Divider(height: 32),
                for (final (rotulo, valor) in detalhes)
                  Padding(
                    padding: const EdgeInsets.only(bottom: 12),
                    child: Column(
                      crossAxisAlignment: CrossAxisAlignment.start,
                      children: [
                        Text(rotulo, style: tema.textTheme.labelLarge),
                        const SizedBox(height: 4),
                        SelectableText(valor),
                      ],
                    ),
                  ),
              ],
            ),
          ),
          const SizedBox(height: 16),
          FilledButton(
            onPressed: () => Navigator.of(context).pop(),
            child: Text(voltar),
          ),
        ],
      ),
    );
  }
}
