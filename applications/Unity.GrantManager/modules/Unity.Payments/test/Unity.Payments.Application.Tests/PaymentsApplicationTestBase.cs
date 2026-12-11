using Xunit;
using Xunit.Sdk;
using Xunit.v3;

[assembly: Parallelization(Mode = ParallelMode.None)]

namespace Unity.Payments;

/* Inherit from this class for your application layer tests.
 * See SampleAppService_Tests for example.
 */
public abstract class PaymentsApplicationTestBase : PaymentsTestBase<PaymentsApplicationTestModule>
{

}
