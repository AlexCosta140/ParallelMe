// import 'package:flutter/material.dart';
//
// import 'cosmos.dart';
//
// class NavegacaoHome extends NavigatorObserver {
//   final _barra = ValueNotifier((visivel: false, habilitada: false));
//   final _pedidos = ValueNotifier(0);
//   Listenable get pedidos => _pedidos;
//
//   Route<dynamic>? _topo;
//   int _rotasRemovidas = 0;
//   bool _emTelaInterna = false;
//   bool _voltando = false;
//   bool _descartada = false;
//
//   @override
//   void didChangeTop(Route<dynamic> topRoute, Route<dynamic>? previousTopRoute) {
//     _topo = topRoute;
//     if (topRoute is PageRoute) _emTelaInterna = !topRoute.isFirst;
//     WidgetsBinding.instance.addPostFrameCallback((_) {
//       if (_descartada) return;
//       _barra.value = (
//         visivel: _emTelaInterna,
//         habilitada: _topo is PageRoute,
//       );
//     });
//   }
//
//   @override
//   void didPop(Route<dynamic> route, Route<dynamic>? previousRoute) {
//     _rotasRemovidas++;
//   }
//
//   Future<void> voltar() async {
//     final nav = navigator;
//     if (nav == null || _voltando || _descartada || _topo is! PageRoute) return;
//
//     _voltando = true;
//     try {
//       while (nav.mounted && !_descartada && _topo is PageRoute) {
//         if (_topo!.isFirst) {
//           _pedidos.value++;
//           return;
//         }
//
//         final removidas = _rotasRemovidas;
//         final tratou = await nav.maybePop();
//         // A saída pode ter sido bloqueada ou pode ter aberto uma confirmação.
//         if (!tratou || removidas == _rotasRemovidas) return;
//       }
//     } finally {
//       _voltando = false;
//     }
//   }
//
//   void dispose() {
//     _descartada = true;
//     _barra.dispose();
//     _pedidos.dispose();
//   }
// }
//
// class BarraHome extends StatelessWidget {
//   const BarraHome({
//     super.key,
//     required this.navegacao,
//     required this.child,
//   });
//
//   final NavegacaoHome navegacao;
//   final Widget child;
//
//   @override
//   Widget build(BuildContext context) => ValueListenableBuilder(
//     valueListenable: navegacao._barra,
//     child: child,
//     builder: (context, barra, navegador) => Column(
//       crossAxisAlignment: CrossAxisAlignment.stretch,
//       children: [
//         if (barra.visivel)
//           Material(
//             color: Theme.of(context).colorScheme.surface,
//             child: SafeArea(
//               bottom: false,
//               child: Padding(
//                 padding: const EdgeInsets.symmetric(horizontal: 16),
//                 child: SizedBox(
//                   height: 48,
//                   child: Align(
//                     alignment: Alignment.centerLeft,
//                     child: MarcaParallelMe(
//                       aoTocar: barra.habilitada ? navegacao.voltar : null,
//                     ),
//                   ),
//                 ),
//               ),
//             ),
//           ),
//         Expanded(
//           child: MediaQuery.removePadding(
//             context: context,
//             removeTop: barra.visivel,
//             child: navegador!,
//           ),
//         ),
//       ],
//     ),
//   );
// }
