import 'package:flutter/foundation.dart';
import 'package:flutter/material.dart';
import 'package:flutter/services.dart';
import 'package:flutter_localizations/flutter_localizations.dart';

import 'api/parallelme_api.dart';
import 'ui/acesso.dart';
import 'ui/cosmos.dart';
import 'ui/multiverso.dart';

void main() {
  WidgetsFlutterBinding.ensureInitialized();
  LicenseRegistry.addLicense(() async* {
    for (final fonte in ['Inter', 'Orbitron']) {
      final licenca = await rootBundle.loadString(
        'assets/fonts/${fonte.toLowerCase()}/OFL.txt',
      );
      yield LicenseEntryWithLineBreaks([fonte], licenca);
    }
  });
  runApp(const MyApp());
}

class MyApp extends StatefulWidget {
  const MyApp({super.key});

  @override
  State<MyApp> createState() => _ParallelMeAppState();
}

class _ParallelMeAppState extends State<MyApp> {
  final _api = ParallelMeApi();
  final _tema = temaParallelMe();

  @override
  void dispose() {
    _api.dispose();
    super.dispose();
  }

  @override
  Widget build(BuildContext context) => ListenableBuilder(
    listenable: _api,
    builder: (context, _) => MaterialApp(
      key: ValueKey(_api.autenticado),
      title: 'ParallelMe',
      debugShowCheckedModeBanner: false,
      theme: _tema,
      locale: const Locale('pt', 'BR'),
      supportedLocales: const [Locale('pt', 'BR')],
      localizationsDelegates: GlobalMaterialLocalizations.delegates,
      home: _api.autenticado
          ? MultiversoTela(api: _api)
          : AcessoTela(api: _api, sessaoExpirada: _api.sessaoExpirada),
    ),
  );
}
