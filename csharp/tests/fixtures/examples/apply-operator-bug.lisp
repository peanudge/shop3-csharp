;;; Copy of shop3/examples/apply-operator-bug.lisp for the oracle fixtures; its test function
;;; APPLY-OPERATOR-BUG-TEST (which calls FIND-PLANS) is left out. PPRINT-T and VARIABLEP are mirrored in
;;; tests/Shop3.OracleTests/FixtureFunctions.cs.
(in-package :shop-user)

(defdomain display-buggy-operator-variable-bindings
    (
     (:method (should-fail ?x)
	      ()
	      (:ordered
	       (!bind-variable ?x)
	       (!check-variable ?x)))

     (:method (should-succeed ?x)
	      ()
	      (:ordered
	       (!bind-variable ?x)
	       (!check-bound ?x)))

     (:operator (!bind-variable ?x)
		;; preconditions
		((assign ?x 12))
		()
		())

     (:operator (!check-bound ?x)
		;; preconditions
		((call pprint-t (quote ?x))
		 (call = (quote ?x) 12))
		()
		())


     (:operator (!check-variable ?x)
		;; preconditions
		((call pprint-t (quote ?x))
		 (call variablep (quote ?x)))
		()
		())))

(defun pprint-t (x)
  "Otherwise PPRINT returns NIL and makes the precondition
fail."
  (pprint x)
  t)

(defproblem this-plan-should-fail
    ()
    (should-fail ?x))

(defproblem this-plan-should-work
    ()
    (should-succeed ?x))

