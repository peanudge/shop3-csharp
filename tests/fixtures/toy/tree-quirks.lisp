(in-package :shop-user)
;;; Plan-tree corner cases (shop3/planning-tree/tree-reductions.lisp), for :plan-tree t:
;;; - unlabeled method branches get gensym'd labels (io/input.lisp:300, :363);
;;; - a variable no step binds stays an (uninterned, standardized) variable in the tree;
;;; - a failed reduction leaves its nonprimitive subtasks under their parent (create-node-children-table keeps
;;;   every recorded subtask, only primitive ones that are not in the plan are dropped), and the parent's label is
;;;   looked up on its FIRST child, so (sub b) shows SUB-VIA-DEEP, the label of the method that failed, not
;;;   SUB-DIRECT, the one its step comes from (explicit labels, so the TREE line pins which one);
;;; - a top-level primitive task is a plan step but not a tree root (all-roots skips primitive nodes);
;;; - an operator without preconditions explains as (AND) under :explanation t.

(defdomain tree-quirks (
  (:operator (!op ?x) () () ((done ?x)))
  (:operator (!fail) ((never)) () ())
  (:method (top)
           ((never)) ((sub a))
           () ((sub b) (loose)))
  (:method (sub ?x) sub-via-deep () ((deep ?x) (!fail)))
  (:method (sub ?x) sub-direct () ((!op ?x)))
  (:method (deep ?x) () ((!op deep)))
  (:method (loose) () ((hold ?z)))
  (:method (hold ?w) () ((!op held)))))

(defproblem p-quirks tree-quirks () ((top) (!op last)))
