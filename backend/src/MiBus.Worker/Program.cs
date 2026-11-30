// Host del Worker. Aún no registra hosted services de negocio; se agregan por hito
// (detección de inactividad, alertas, agregaciones…) según docs/07-plan.md.
var builder = Host.CreateApplicationBuilder(args);

var host = builder.Build();
host.Run();
