;;; Domains and problem of shop3/tests/sort-by-tests.lisp, search-tests.lisp and
;;; plan-num-limit-tests.lisp (Task 20), taken out of their DEF-FIXTUREs. The three files
;;; define the same SORT-BY domain and SIMPLE-SORT-BY problem (search-tests and
;;; plan-num-limit-tests with :redefine-ok t); sort-by-tests adds SORT-BY-HIGHEST.
;;; The problem names no domain: each case passes :domain, as the upstream FIND-PLANS calls do.
;;; Left out: the FIND-PLANS-STACK (explicit-stack search) and :which :random tests.
(in-package :shop-user)

(defdomain sort-by
    ((:method (sorting)
       (:sort-by ?v
                 (alt ?x ?v))
       (!choose-alt ?x))

     (:op (!choose-alt ?x)
      :add ((chosen ?x)))))

(defdomain sort-by-highest
    ((:method (sorting)
       (:sort-by ?v #'>
                 (alt ?x ?v))
       (!choose-alt ?x))

     (:op (!choose-alt ?x)
      :add ((chosen ?x)))))

(defproblem (simple-sort-by :redefine-ok t)
    ((alt a 1)
     (alt b 2)
     (alt c 3))
  (sorting))
