part of 'arquivos_realidade.dart';

String _rotuloPeriodoArquivos(BuildContext context, DateTimeRange periodo) {
  final calendario = MaterialLocalizations.of(context);
  return '${calendario.formatCompactDate(periodo.start)} a '
      '${calendario.formatCompactDate(periodo.end)}';
}

class _PeriodoArquivosTela extends StatefulWidget {
  const _PeriodoArquivosTela({required this.periodo});

  final DateTimeRange? periodo;

  @override
  State<_PeriodoArquivosTela> createState() => _PeriodoArquivosTelaState();
}

class _PeriodoArquivosTelaState extends State<_PeriodoArquivosTela> {
  late DateTimeRange? _periodo = widget.periodo;

  Future<void> _escolher() async {
    final escolhido = await showDateRangePicker(
      context: context,
      firstDate: DateTime(2000),
      lastDate: DateTime.now(),
      initialDateRange: _periodo,
      helpText: 'Período de envio',
    );
    if (!mounted || escolhido == null) return;
    setState(() => _periodo = escolhido);
  }

  @override
  Widget build(BuildContext context) {
    final periodo = _periodo;
    return Scaffold(
      appBar: AppBar(title: const Text('Período de envio dos arquivos')),
      body: ColunaCentral(
        largura: 620,
        children: [
          OutlinedButton.icon(
            onPressed: _escolher,
            icon: const Icon(Icons.calendar_today_outlined),
            label: Text(
              periodo == null
                  ? 'Escolher datas'
                  : _rotuloPeriodoArquivos(context, periodo),
            ),
          ),
          const SizedBox(height: 12),
          FilledButton(
            onPressed: periodo == null
                ? null
                : () => Navigator.of(context).pop(periodo),
            child: const Text('Aplicar período'),
          ),
        ],
      ),
    );
  }
}
