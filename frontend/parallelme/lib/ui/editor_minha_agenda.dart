part of 'minha_agenda.dart';

class _RascunhoAgenda {
  const _RascunhoAgenda(
    this.titulo, {
    this.dia,
    this.hora,
    this.repeticao = RepeticaoAgenda.unica,
  });

  final String titulo;
  final DateTime? dia;
  final TimeOfDay? hora;
  final RepeticaoAgenda repeticao;
}

class _EditorAgenda extends StatefulWidget {
  const _EditorAgenda({
    required this.agenda,
    required this.fusoPadrao,
    this.item,
    this.rascunho,
  });

  final AgendaPessoal agenda;
  final String fusoPadrao;
  final ItemAgenda? item;
  final _RascunhoAgenda? rascunho;

  @override
  State<_EditorAgenda> createState() => _EditorAgendaState();
}

class _EditorAgendaState extends State<_EditorAgenda> {
  final _form = GlobalKey<FormState>();
  late final _titulo = TextEditingController(
    text: widget.item?.titulo ?? widget.rascunho?.titulo,
  );
  late final _anotacao = TextEditingController(text: widget.item?.anotacao);
  late final _id = _gerarId();
  late var _fuso = widget.item?.fuso ?? widget.fusoPadrao;
  late var _dia = widget.item?.inicio ?? widget.rascunho?.dia;
  late var _hora = widget.rascunho?.hora ?? _horaAtual();
  late var _repeticao =
      widget.item?.repeticao ??
      widget.rascunho?.repeticao ??
      RepeticaoAgenda.unica;
  late var _agendado = _dia != null || _hora != null;
  bool _salvando = false;
  String? _erro;

  TimeOfDay? _horaAtual() {
    final item = widget.item;
    if (item == null || item.inicio == null) return null;
    final partes = item.horario!.split(':');
    return TimeOfDay(hour: int.parse(partes[0]), minute: int.parse(partes[1]));
  }

  String _gerarId() {
    final aleatorio = Random.secure();
    final bytes = List.generate(16, (_) => aleatorio.nextInt(256));
    bytes[6] = (bytes[6] & 0x0f) | 0x40;
    bytes[8] = (bytes[8] & 0x3f) | 0x80;
    final hex = bytes.map((b) => b.toRadixString(16).padLeft(2, '0')).join();
    return [
      hex.substring(0, 8),
      hex.substring(8, 12),
      hex.substring(12, 16),
      hex.substring(16, 20),
      hex.substring(20),
    ].join('-');
  }

  Future<void> _escolherDia() async {
    final hoje = noFusoPreferido(context, DateTime.now());
    final escolhido = await showDatePicker(
      context: context,
      initialDate: _dia ?? hoje,
      firstDate: DateTime(2000),
      lastDate: DateTime(2099, 12, 31),
    );
    if (mounted && escolhido != null) setState(() => _dia = escolhido);
  }

  Future<void> _escolherHora() async {
    final escolhida = await showTimePicker(
      context: context,
      initialTime: _hora ?? const TimeOfDay(hour: 9, minute: 0),
    );
    if (mounted && escolhida != null) setState(() => _hora = escolhida);
  }

  Future<void> _escolherFuso() async {
    final escolhido = await Navigator.of(context).push<String>(
      MaterialPageRoute(builder: (_) => EscolherFusoTela(atual: _fuso)),
    );
    if (mounted && escolhido != null) setState(() => _fuso = escolhido);
  }

  Future<void> _salvar() async {
    if (!_form.currentState!.validate() || _salvando) return;
    final hora = _hora;
    final dia = _dia;
    if (_agendado && (hora == null || dia == null)) {
      setState(() => _erro = 'Selecione a data e a hora.');
      return;
    }
    setState(() {
      _salvando = true;
      _erro = null;
    });
    try {
      await widget.agenda.gravar(_id, widget.item, {
        'titulo': _titulo.text.trim(),
        'anotacao': _anotacao.text.trim(),
        if (_agendado) ...{
          'dataInicial': isoDiaAgenda(dia!),
          'horario':
              '${hora!.hour.toString().padLeft(2, '0')}:${hora.minute.toString().padLeft(2, '0')}:00',
          'fuso': _fuso,
        },
        'repeticao': (_agendado ? _repeticao : RepeticaoAgenda.unica).codigo,
      });
      if (mounted) Navigator.pop(context);
    } catch (erro) {
      if (mounted) setState(() => _erro = erroVisivel(erro));
    } finally {
      if (mounted) setState(() => _salvando = false);
    }
  }

  @override
  void dispose() {
    _titulo.dispose();
    _anotacao.dispose();
    super.dispose();
  }

  @override
  Widget build(BuildContext context) => PopScope(
    canPop: !_salvando,
    child: Scaffold(
      appBar: AppBar(
        title: Text(
          widget.item == null ? 'Novo item da agenda' : 'Editar item',
        ),
      ),
      body: Form(
        key: _form,
        child: ColunaCentral(
          largura: 620,
          children: [
            TextFormField(
              controller: _titulo,
              enabled: !_salvando,
              maxLength: 120,
              decoration: const InputDecoration(labelText: 'Título'),
              textCapitalization: TextCapitalization.sentences,
              validator: (valor) =>
                  (valor?.trim().isEmpty ?? true) ? 'Escreva um título.' : null,
            ),
            const SizedBox(height: 8),
            TextFormField(
              controller: _anotacao,
              enabled: !_salvando,
              maxLength: 3000,
              minLines: 3,
              maxLines: 7,
              decoration: const InputDecoration(labelText: 'Anotação'),
              textCapitalization: TextCapitalization.sentences,
            ),
            SwitchListTile(
              value: _agendado,
              title: const Text('Definir data e horário'),
              subtitle: const Text(
                'Deixe desligado para guardar uma anotação sem aviso.',
              ),
              onChanged: _salvando
                  ? null
                  : (valor) => setState(() => _agendado = valor),
            ),
            if (_agendado) ...[
              const SizedBox(height: 8),
              Wrap(
                spacing: 10,
                runSpacing: 8,
                children: [
                  OutlinedButton.icon(
                    onPressed: _salvando ? null : _escolherDia,
                    icon: const Icon(Icons.calendar_month_outlined),
                    label: Text(
                      _dia == null
                          ? 'Escolher data'
                          : MaterialLocalizations.of(context)
                                .formatFullDate(_dia!),
                    ),
                  ),
                  OutlinedButton.icon(
                    onPressed: _salvando ? null : _escolherHora,
                    icon: const Icon(Icons.schedule_rounded),
                    label: Text(
                      _hora == null
                          ? 'Escolher horário'
                          : horaPreferida(context, _hora!),
                    ),
                  ),
                ],
              ),
              ListTile(
                contentPadding: EdgeInsets.zero,
                leading: const Icon(Icons.public_outlined),
                title: const Text('Fuso horário'),
                subtitle: Text(_fuso.replaceAll('_', ' ')),
                trailing: const Icon(Icons.chevron_right_rounded),
                onTap: _salvando ? null : _escolherFuso,
              ),
              DropdownButtonFormField<RepeticaoAgenda>(
                initialValue: _repeticao,
                decoration: const InputDecoration(labelText: 'Repetição'),
                isExpanded: true,
                items: [
                  for (final opcao in RepeticaoAgenda.values)
                    DropdownMenuItem(value: opcao, child: Text(opcao.rotulo)),
                ],
                onChanged: _salvando
                    ? null
                    : (valor) => setState(() => _repeticao = valor!),
              ),
              if (_repeticao == RepeticaoAgenda.mensal)
                const Padding(
                  padding: EdgeInsets.only(top: 8),
                  child: Text(
                    'Se o mês não tiver o dia escolhido, o aviso volta no mês seguinte que tiver.',
                  ),
                ),
            ],
            const SizedBox(height: 18),
            if (_erro case final String erro)
              Padding(
                padding: const EdgeInsets.only(bottom: 8),
                child: Aviso(erro, erro: true),
              ),
            FilledButton(
              onPressed: _salvando ? null : _salvar,
              child: Text(_salvando ? 'Salvando…' : 'Salvar item'),
            ),
          ],
        ),
      ),
    ),
  );
}
