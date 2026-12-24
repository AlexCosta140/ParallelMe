part of 'registros_vida.dart';

class _RegistroSalvoTela extends StatelessWidget {
  const _RegistroSalvoTela({
    required this.tipo,
    required this.titulo,
    required this.privada,
    required this.abrirRegistro,
  });

  final TipoRegistro tipo;
  final String titulo;
  final bool privada;
  final Future<bool?> Function(BuildContext) abrirRegistro;

  @override
  Widget build(BuildContext context) => Scaffold(
    appBar: AppBar(title: Text('${tipo.nome} salva')),
    body: ColunaCentral(
      largura: 680,
      children: [
        PainelCosmos(
          child: Column(
            crossAxisAlignment: CrossAxisAlignment.start,
            children: [
              Icon(
                Icons.check_circle_outline_rounded,
                size: 36,
                color: Theme.of(context).colorScheme.primary,
              ),
              const SizedBox(height: 12),
              Text(titulo, style: Theme.of(context).textTheme.headlineSmall),
              const SizedBox(height: 10),
              Chip(label: Text(privada ? 'Privada' : 'Compartilhada')),
            ],
          ),
        ),
        const SizedBox(height: 14),
        FilledButton.icon(
          onPressed: () async {
            await abrirRegistro(context);
            if (context.mounted) Navigator.of(context).pop();
          },
          icon: const Icon(Icons.menu_book_outlined),
          label: Text('Abrir ${tipo.nome.toLowerCase()}'),
        ),
        TextButton(
          onPressed: () => Navigator.of(context).pop(),
          child: const Text('Concluir'),
        ),
      ],
    ),
  );
}
