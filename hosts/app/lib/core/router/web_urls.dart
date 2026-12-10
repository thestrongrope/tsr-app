import 'package:go_router/go_router.dart';

/// Router settings that depend on where the app runs. Call once, before the
/// router is built.
///
/// On the web the address bar must follow every screen, so that a reload, a
/// bookmark or a copied link opens the screen the person was on. Most screens
/// are opened with `push`, which go_router leaves out of the address unless
/// this option is on. Phones and desktop builds have no address bar and keep
/// the default.
void applyRouterOptions({required bool isWeb}) {
  GoRouter.optionURLReflectsImperativeAPIs = isWeb;
}

/// The screen to return to after a reload, or null. Read it before `runApp`:
/// the loading screen shown before the router exists resets the browser's
/// address to "/". [defaultRouteName] is the platform's start route, which on
/// the web is the address in the bar.
String? startAddress({required bool isWeb, required String defaultRouteName}) {
  if (!isWeb) return null;
  if (defaultRouteName.isEmpty || defaultRouteName == '/') return null;
  return defaultRouteName;
}
