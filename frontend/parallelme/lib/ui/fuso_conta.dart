import 'package:flutter/material.dart';
import 'package:timezone/data/latest.dart' as base;
import 'package:timezone/timezone.dart' as tz;

import 'cosmos.dart';
import 'preferencias_visuais.dart';

bool _carregada = false;

Map<String, tz.Location> _fusosIana() {
  if (!_carregada) {
    base.initializeTimeZones();
    _carregada = true;
  }
  return tz.timeZoneDatabase.locations;
}

tz.Location? _fusoSalvo(BuildContext context) {
  final dados = PreferenciasVisuais.de(context);
  if (dados?['fusoHorarioAutomatico'] != false) return null;
  return _fusosIana()[dados?['fusoHorarioId']];
}

DateTime noFusoPreferido(BuildContext context, DateTime instante) {
  final fuso = _fusoSalvo(context);
  return fuso == null ? instante.toLocal() : tz.TZDateTime.from(instante, fuso);
}

DateTime criarNoFusoPreferido(
  BuildContext context,
  DateTime dia,
  TimeOfDay hora,
) {
  final fuso = _fusoSalvo(context);
  return fuso == null
      ? DateTime(dia.year, dia.month, dia.day, hora.hour, hora.minute)
      : tz.TZDateTime(
          fuso,
          dia.year,
          dia.month,
          dia.day,
          hora.hour,
          hora.minute,
        );
}

String nomeFusoPreferido(BuildContext context) =>
    _fusoSalvo(context)?.name ?? 'Fuso do dispositivo';

const _fusosBrasil = {
  'America/Sao_Paulo': 'São Paulo e Brasília',
  'America/Belem': 'Belém',
  'America/Recife': 'Recife',
  'America/Manaus': 'Manaus',
  'America/Campo_Grande': 'Campo Grande',
  'America/Rio_Branco': 'Rio Branco',
  'America/Noronha': 'Fernando de Noronha',
  'UTC': 'UTC',
};

class EscolherFusoTela extends StatefulWidget {
  const EscolherFusoTela({super.key, this.atual});
  final String? atual;

  @override
  State<EscolherFusoTela> createState() => _EscolherFusoTelaState();
}

class _EscolherFusoTelaState extends State<EscolherFusoTela> {
  late final _locais = _fusosIana();
  late final _nomes = [
    ..._fusosBrasil.keys.where(_locais.containsKey),
    ...(_locais.keys
        .where((id) => id.contains('/') && !_fusosBrasil.containsKey(id))
        .toList()
      ..sort()),
  ];
  String _busca = '';

  @override
  Widget build(BuildContext context) {
    final lista = _busca.isEmpty
        ? _nomes
        : _nomes
              .where(
                (id) =>
                    id.replaceAll('_', ' ').toLowerCase().contains(_busca) ||
                    (_fusosBrasil[id]?.toLowerCase().contains(_busca) ?? false),
              )
              .toList();
    return Scaffold(
      appBar: AppBar(title: const Text('Escolher fuso horário')),
      body: SafeArea(
        top: false,
        child: Center(
          child: ConstrainedBox(
            constraints: const BoxConstraints(maxWidth: 740),
            child: Column(
              children: [
                Padding(
                  padding: const EdgeInsets.all(16),
                  child: TextField(
                    onChanged: (valor) =>
                        setState(() => _busca = valor.trim().toLowerCase()),
                    decoration: const InputDecoration(
                      hintText: 'Busque uma cidade ou um fuso IANA',
                      prefixIcon: Icon(Icons.search_rounded),
                    ),
                  ),
                ),
                Expanded(
                  child: lista.isEmpty
                      ? const Padding(
                          padding: EdgeInsets.all(16),
                          child: Align(
                            alignment: Alignment.topCenter,
                            child: Aviso('Nenhum fuso encontrado.'),
                          ),
                        )
                      : ListView.separated(
                          padding: const EdgeInsets.fromLTRB(16, 0, 16, 16),
                          itemCount: lista.length,
                          separatorBuilder: (_, index) =>
                              const SizedBox(height: 8),
                          itemBuilder: (context, indice) {
                            final id = lista[indice];
                            final local = tz.TZDateTime.now(_locais[id]!);
                            return Card(
                              child: ListTile(
                                title: Text(
                                  _fusosBrasil[id] ?? id.replaceAll('_', ' '),
                                ),
                                subtitle: Text(id),
                                leading: Icon(
                                  id == widget.atual
                                      ? Icons.check_circle_outline
                                      : Icons.public_rounded,
                                ),
                                trailing: Text(
                                  horaPreferida(
                                    context,
                                    TimeOfDay.fromDateTime(local),
                                  ),
                                ),
                                onTap: () => Navigator.of(context).pop(id),
                              ),
                            );
                          },
                        ),
                ),
              ],
            ),
          ),
        ),
      ),
    );
  }
}
