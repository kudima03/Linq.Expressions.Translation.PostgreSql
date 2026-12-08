using System.Linq.Expressions;

namespace Linq.Expressions.Translation.PostgreSql.Translation;

// A constant operand of an operation that failed when it was evaluated: left to the
// database, the operation has to be hidden from the planner, which folds an
// operation on constants alone and fails the statement before any row reaches it.
internal sealed class DeferredConstant(ConstantExpression constant) : Expression
{
    public ConstantExpression Operand { get; } = constant;

    public override ExpressionType NodeType => ExpressionType.Extension;

    public override Type Type => Operand.Type;

    // Whether an operation holds an operand that failed to evaluate, also in a
    // lambda of a query below it.
    public static bool IsIn(Expression operation)
    {
        Finder finder = new();
        _ = finder.Visit(operation);
        return finder.Found;
    }

    protected override Expression VisitChildren(ExpressionVisitor visitor)
    {
        return this;
    }

    private sealed class Finder : ExpressionVisitor
    {
        public bool Found { get; private set; }

        protected override Expression VisitExtension(Expression node)
        {
            Found |= node is DeferredConstant;
            return base.VisitExtension(node);
        }
    }
}
