(in-package :shop-user)
;;; A domain-written (!!inop) is SHOP-USER::!!INOP, not SHOP3's own SHOP::!!INOP (io/input.lisp:635, :689): it is an
;;; ordinary internal operator, so it stays in the plan and is not treated as immediate (search.lisp:433).
;;; Reduced from a Task 12 review repro.

(defdomain unord (
  (:operator (!put ?x) ((free ?x)) ((free ?x)) ((placed ?x)))
  (:operator (!need ?x ?y) ((placed ?x) (placed ?y)) () ((ok ?x ?y)))
  (:operator (!mark ?x) () () ((marked ?x)) 2)
  (:operator (!!inop) () () () 0)
  (:method (top) () (:unordered (pair a b) (:ordered (single c) (pair c d)) (:immediate single e)))
  (:method (pair ?x ?y) ((free ?x)) (:ordered (!put ?x) (finish ?x ?y))
           ((placed ?x)) (:unordered (!mark ?x) (finish ?x ?y)))
  (:method (finish ?x ?y) ((free ?y)) ((!put ?y) (!need ?x ?y))
           () ((!!inop)))
  (:method (single ?x) ((free ?x)) ((!put ?x))
           () ((!mark ?x)))
  (:method (choose) ((cand ?z)) (:unordered (!mark ?z) (single ?z)))
  (:method (two) () (:unordered (choose) (choose) (pair b c)))))
(defproblem unord-q unord ((free b) (free c) (cand x) (cand b) (cand y)) ((two) (top)))
(defproblem unord-r unord ((free d) (cand d) (cand c)) (:unordered (two) (:ordered (choose) (pair d c))))
(defproblem unord-p unord ((free a) (free b) (free c) (free e)) ((top)))
